using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class InteractionTextModel
    {
        private const int DraftCount = 3;
        private readonly LocalTextClient textClient = new LocalTextClient();
        private CancellationTokenSource generationCancellation;
        private string generationMessage;

        private string textServer = "http://127.0.0.1:8080/v1";
        private string textModel;
        private string modelListMessage;
        private bool loadingModels;

        public string TextServer
        {
            get => textServer;
            set
            {
                if (textServer == value) return;
                textServer = value;
                textModels.Clear();
                TextModel = null;
                ModelListMessage = "";
                OnPropertyChanged();
            }
        }

        public string TextModel
        {
            get => textModel;
            set { textModel = value; OnPropertyChanged(); }
        }

        private readonly ObservableCollection<string> textModels = new ObservableCollection<string>();
        public ObservableCollection<string> TextModels => textModels;
        public string ModelListMessage
        {
            get => modelListMessage;
            private set { modelListMessage = value; OnPropertyChanged(); }
        }

        public ICommand RefreshTextModels { get; private set; }
        private bool IsGenerating => generationCancellation != null;

        public string GenerationMessage
        {
            get => generationMessage;
            private set { generationMessage = value; OnPropertyChanged(); }
        }

        public string BatchScope
        {
            get
            {
                if (!CanEdit || owner.SelectedCharacter == null || owner.InteractionList.SelectedInteraction == null) return "";
                var missing = CountMissingDrafts();
                return $"{owner.SelectedCharacter.Name} / {owner.InteractionList.SelectedInteraction.Name}"
                    + $"　対象 {owner.Matrix.Cells.Count} セル・未完了 {missing.cells} セル・不足 {missing.drafts} 案";
            }
        }

        public ICommand GenerateNarration { get; private set; }
        public ICommand GenerateDrafts { get; private set; }
        public ICommand GenerateBatch { get; private set; }
        public ICommand StopGeneration { get; private set; }
        public ICommand ClearDrafts { get; private set; }
        public ICommand UseDraft { get; private set; }
        public ICommand QueueImageDraft { get; private set; }
        public ICommand UnqueueImageDraft { get; private set; }
        public string QueuedImageDraftLabel => Current?.QueuedImageDraftId == null
            ? "このセルの画像生成候補は未指定です。"
            : "画像生成に指定した案：" + (Current.TextDrafts.ToList().FindIndex(draft => draft.Id == Current.QueuedImageDraftId) + 1);

        private void InitializeGeneration()
        {
            RefreshTextModels = new RelayCommand(async () => await RefreshTextModelsAsync(), () => !loadingModels && !IsGenerating);
            GenerateNarration = new RelayCommand<NarrationEditor>(async editor => await GenerateNarrationAsync(editor),
                editor => !IsGenerating && editor != null && NarrationEditors.Contains(editor)
                    && editor.Drafts.Any(d => string.IsNullOrWhiteSpace(d.Text)));
            GenerateDrafts = new RelayCommand(async () => await GenerateDraftsAsync(),
                () => CanEdit && !IsGenerating && MissingDrafts(Current) > 0);
            GenerateBatch = new RelayCommand(async () => await GenerateBatchAsync(),
                () => CanEdit && !IsGenerating && CountMissingDrafts().drafts > 0);
            StopGeneration = new RelayCommand(() => generationCancellation?.Cancel(),
                () => IsGenerating && !generationCancellation.IsCancellationRequested);
            ClearDrafts = new RelayCommand(() =>
            {
                Current.QueuedImageDraftId = null;
                Current.TextDrafts.Clear();
                NotifyGenerationScope();
                GenerationMessage = "候補を消去しました。文章案を生成できます。";
            }, () => CanEdit && !IsGenerating && Current.TextDrafts.Count > 0);
            UseDraft = new RelayCommand<SceneTextDraft>(ApplyDraft,
                draft => CanEdit && !IsGenerating && Current.TextDrafts.Contains(draft));
            QueueImageDraft = new RelayCommand<SceneTextDraft>(draft =>
            {
                if (string.IsNullOrWhiteSpace(draft.ImagePrompt))
                {
                    GenerationMessage = "画像プロンプトを入力してください。";
                    return;
                }
                Current.QueuedImageDraftId = draft.Id;
                NotifyGenerationScope();
                GenerationMessage = "画像生成に使う案を指定しました。「画像生成」タブで文章候補の一括対象を確認できます。";
            }, draft => CanEdit && !IsGenerating && Current.TextDrafts.Contains(draft));
            UnqueueImageDraft = new RelayCommand(() =>
            {
                Current.QueuedImageDraftId = null;
                NotifyGenerationScope();
            }, () => CanEdit && !IsGenerating && Current.QueuedImageDraftId != null);
        }

        public async Task RefreshTextModelsAsync()
        {
            if (!RefreshTextModels.CanExecute(null)) return;
            var server = TextServer;
            var selected = TextModel;
            loadingModels = true;
            CommandManager.InvalidateRequerySuggested();
            ModelListMessage = "モデル一覧を取得しています…";
            try
            {
                var models = await textClient.ListModelsAsync(server);
                if (server != TextServer) return;

                textModels.Clear();
                foreach (var model in models) textModels.Add(model);
                TextModel = models.Contains(selected) ? selected : models.Length == 1 ? models[0] : null;
                ModelListMessage = models.Length == 0 ? "利用できるモデルがありません。"
                    : TextModel == null ? "使用するモデルを選んでください。" : $"モデル一覧を取得しました（{models.Length}件）。";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is HttpRequestException || ex is OperationCanceledException
                || ex is JsonException || ex is IOException || ex is InvalidDataException)
            {
                if (server == TextServer)
                    ModelListMessage = ex is ArgumentException ? ex.Message : "モデル一覧を取得できません。llama-serverの起動状態とAPI URLを確認してください。";
            }
            finally
            {
                loadingModels = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private static int MissingDrafts(CellText entry) =>
            DraftCount - (entry?.TextDrafts.Count(item => item.HasEmployeeDialogue) ?? 0);

        private (int cells, int drafts) CountMissingDrafts()
        {
            var cells = 0;
            var drafts = 0;
            var characterId = owner.SelectedCharacter?.Id;
            var interactionId = owner.InteractionList.SelectedInteraction?.Id;
            if (characterId == null || interactionId == null) return (0, 0);
            foreach (var cell in owner.Matrix.Cells)
            {
                entries.TryGetValue(Key(characterId, interactionId, cell.Action.Id, cell.Reaction.Id), out var entry);
                var missing = MissingDrafts(entry);
                if (missing == 0) continue;
                cells++;
                drafts += missing;
            }
            return (cells, drafts);
        }

        private void NotifyGenerationScope()
        {
            OnPropertyChanged(nameof(BatchScope));
            OnPropertyChanged(nameof(QueuedImageDraftLabel));
            CommandManager.InvalidateRequerySuggested();
        }

        private static string DescribeScene(Character character, InteractionType interaction, MatrixCell cell, CellText entry) =>
            $"従業員：{character.Name}\n口調：{character.Voice}\n設定：{character.Description}"
            + $"\n交流：{interaction.Name} {interaction.Description}"
            + $"\n行動：{cell.Action.Label} {cell.Action.Prompt}"
            + $"\n反応：{cell.Reaction.Label} {cell.Reaction.Prompt}"
            + $"\nセルへの追加指示（画像に合わせる仕草など）：{entry.TextInstruction}";

        public async Task GenerateNarrationAsync(NarrationEditor editor)
        {
            if (!GenerateNarration.CanExecute(editor)) return;
            var model = TextModel?.Trim();
            if (string.IsNullOrWhiteSpace(model))
            {
                editor.Message = "モデル一覧からモデルを選択してください。";
                return;
            }
            Uri endpoint;
            try { endpoint = LocalTextClient.ResolveEndpoint(TextServer); }
            catch (ArgumentException ex) { editor.Message = ex.Message; return; }

            var scene = DescribeScene(owner.SelectedCharacter, owner.InteractionList.SelectedInteraction,
                owner.Matrix.SelectedCell, Current);
            string[] Existing() => editor.Drafts.Select(d => d.Text).Concat(editor.Adopted)
                .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().ToArray();
            using var cancellation = new CancellationTokenSource();
            generationCancellation = cancellation;
            NotifyGenerationScope();
            var added = 0;
            var error = "";
            try
            {
                foreach (var slot in editor.Drafts)
                {
                    if (!string.IsNullOrWhiteSpace(slot.Text)) continue;
                    editor.Message = $"生成中（追加 {added} 案）";
                    try
                    {
                        var line = await textClient.GenerateNarrationAsync(endpoint, model, scene, Existing(),
                            editor.BeforeSpeech, cancellation.Token);
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (!NarrationEditors.Contains(editor)) return;
                        if (!string.IsNullOrWhiteSpace(slot.Text)) continue;
                        if (Existing().Contains(line))
                            throw new InvalidDataException("候補または採用済みの文章と重複しました。");
                        slot.Text = line;
                        added++;
                    }
                    catch (Exception ex) when (ex is JsonException or InvalidDataException)
                    {
                        if (!NarrationEditors.Contains(editor)) return;
                        error = ex is JsonException ? "応答のJSON形式が不正です。" : ex.Message;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { error = "中断しました。"; }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
            {
                error = "LLMへの接続または応答に失敗しました。接続先とモデルを確認してください。";
            }
            finally
            {
                generationCancellation = null;
                NotifyGenerationScope();
            }
            editor.Message = $"追加 {added} 案。" + error + (added > 0 ? "候補を保存してください。" : "");
        }

        public Task GenerateDraftsAsync() => GenerateDrafts.CanExecute(null)
            ? GenerateAsync(false) : Task.CompletedTask;

        public Task GenerateBatchAsync() => GenerateBatch.CanExecute(null)
            ? GenerateAsync(true) : Task.CompletedTask;

        private async Task GenerateAsync(bool batch)
        {
            var model = TextModel?.Trim();
            if (string.IsNullOrWhiteSpace(model))
            {
                GenerationMessage = "モデル一覧を取得し、使用するモデルを選んでください。";
                return;
            }

            Uri endpoint;
            try { endpoint = LocalTextClient.ResolveEndpoint(TextServer); }
            catch (ArgumentException ex) { GenerationMessage = ex.Message; return; }

            // Confirm the referenced character and interaction are saved before creating checkpoints.
            if (batch && !TrySave())
            {
                GenerationMessage = "一括生成を開始できません：" + Message;
                return;
            }

            var character = owner.SelectedCharacter;
            var interaction = owner.InteractionList.SelectedInteraction;
            var scope = $"{character.Name} / {interaction.Name}";
            var cells = batch ? owner.Matrix.Cells.ToArray() : new[] { owner.Matrix.SelectedCell };
            var targets = cells.Select(cell =>
            {
                var entry = GetOrCreateEntry(character.Id, interaction.Id, cell);
                var scene = DescribeScene(character, interaction, cell, entry);
                return (entry, cell.Label, scene);
            }).Where(target => MissingDrafts(target.entry) > 0).ToArray();

            var failures = new List<string>();
            var generated = 0;
            var fatalError = "";
            using var cancellation = new CancellationTokenSource();
            generationCancellation = cancellation;
            NotifyGenerationScope();
            try
            {
                foreach (var (entry, label, scene) in targets)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    var missing = MissingDrafts(entry);
                    var cellError = "";
                    for (var attempt = 0; attempt < missing; attempt++)
                    {
                        GenerationMessage = $"{scope}\n生成中：{label}（{attempt + 1}/{missing}）・追加 {generated} 案";
                        SceneTextDraft draft;
                        try
                        {
                            var existing = entry.TextDrafts.Where(item => item.HasEmployeeDialogue).ToArray();
                            draft = await textClient.GenerateAsync(endpoint, model, scene, existing, cancellation.Token);
                        }
                        catch (Exception ex) when (ex is JsonException || ex is InvalidDataException)
                        {
                            cellError = ex is JsonException ? "応答のJSON形式が不正です。" : ex.Message;
                            continue;
                        }
                        catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
                        {
                            cancellation.Token.ThrowIfCancellationRequested();
                            fatalError = $"{label}：LLMへの接続または応答に失敗しました。接続先とモデルを確認してください。";
                            break;
                        }

                        cancellation.Token.ThrowIfCancellationRequested();
                        var blank = entry.TextDrafts.FirstOrDefault(item => !item.HasEmployeeDialogue);
                        var index = blank == null ? -1 : entry.TextDrafts.IndexOf(blank);
                        if (blank != null)
                            entry.TextDrafts[index] = blank.WithEmployeeDialogue(draft.EmployeeDialogue);
                        else if (entry.TextDrafts.Count < DraftCount)
                            entry.TextDrafts.Add(draft);
                        else
                            break;
                        if (batch)
                        {
                            try { SaveEntries(); }
                            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                            {
                                if (blank != null) entry.TextDrafts[index] = blank;
                                else entry.TextDrafts.Remove(draft);
                                fatalError = $"{label}：文章を保存できません。{ex.Message}";
                                break;
                            }
                        }
                        generated++;
                        NotifyGenerationScope();
                    }
                    if (cellError.Length > 0) failures.Add($"{label}：{cellError}");
                    if (fatalError.Length > 0) break;
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            finally
            {
                generationCancellation = null;
                NotifyGenerationScope();
            }

            var remaining = targets.Sum(target => MissingDrafts(target.entry));
            var state = cancellation.IsCancellationRequested ? "中断しました。" : fatalError.Length > 0 ? "停止しました。" : "処理が完了しました。";
            var details = string.Join("\n", failures);
            GenerationMessage = $"{scope}　{state} 追加 {generated} 案・残り {remaining} 案"
                + (batch && generated > 0 ? "。生成した案を保存しました。" : "。")
                + (remaining > 0 ? "生成ボタンで不足分を再開できます。" : "")
                + (fatalError.Length > 0 ? "\n" + fatalError : "")
                + (details.Length > 0 ? "\n" + details : "");
        }

        private void ApplyDraft(SceneTextDraft draft)
        {
            if (!draft.HasEmployeeDialogue)
            {
                GenerationMessage = "適用する案の従業員のセリフを入力してください。";
                return;
            }

            if (!string.IsNullOrWhiteSpace(draft.CustomerDialogue)) Current.CustomerDialogue = draft.CustomerDialogue;
            if (!string.IsNullOrWhiteSpace(draft.PlayerDialogue)) Current.PlayerDialogue = draft.PlayerDialogue;
            if (!string.IsNullOrWhiteSpace(draft.PreDialogueNarration)) Current.PreDialogueNarration = draft.PreDialogueNarration;
            if (!string.IsNullOrWhiteSpace(draft.Narration)) Current.Narration = draft.Narration;
            var pattern = Current.Dialogues.FirstOrDefault(item => item.Text == draft.EmployeeDialogue)
                ?? Current.Dialogues.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.Text));
            if (pattern == null)
            {
                pattern = new DialoguePattern { Text = draft.EmployeeDialogue };
                Current.Dialogues.Add(pattern);
            }
            else
            {
                pattern.Text = draft.EmployeeDialogue;
            }
            CollectionViewSource.GetDefaultView(Current.Dialogues).MoveCurrentTo(pattern);
            owner.ImageGallery.SelectedDialogue = pattern;
            GenerationMessage = "案を交流文章に反映しました。画像と組にするには、生成画像一覧で採用してください。";
        }
    }
}

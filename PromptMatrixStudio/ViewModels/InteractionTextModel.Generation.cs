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
        public GenerationReport EmployeeReport { get; } = new();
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
                if (!CanEditEmployee || owner.InteractionList.SelectedInteraction == null) return "";
                var missing = CountMissingDrafts();
                return $"{owner.SelectedCharacter.Name} / {owner.InteractionList.SelectedInteraction.Name}"
                    + $"　対象 {owner.Matrix.Cells.Count} セル・未完了 {missing.cells} セル・不足 {missing.drafts} 案";
            }
        }

        public bool CanSelectNarrationMode => !IsGenerating;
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
            GenerateNarrationBatch = new RelayCommand(async () => await GenerateNarrationBatchAsync(),
                () => !IsGenerating && MissingNarration() > 0);
            GenerateNarration = new RelayCommand<NarrationEditor>(async editor => await GenerateNarrationAsync(editor),
                editor => !IsGenerating && editor != null && NarrationEditors.Contains(editor)
                    && editor.Drafts.Any(d => string.IsNullOrWhiteSpace(d.Text)));
            GenerateDrafts = new RelayCommand(async () => await GenerateDraftsAsync(),
                () => CanEditEmployee && !IsGenerating && MissingDrafts(Current) > 0);
            GenerateBatch = new RelayCommand(async () => await GenerateBatchAsync(),
                () => CanEditEmployee && !IsGenerating && CountMissingDrafts().drafts > 0);
            StopGeneration = new RelayCommand(() => generationCancellation?.Cancel(),
                () => IsGenerating && !generationCancellation.IsCancellationRequested);
            ClearDrafts = new RelayCommand(() =>
            {
                if (!ClearDrafts.CanExecute(null)) return;
                var drafts = Current.TextDrafts;
                for (int i = 0; i < drafts.Count; i++)
                    drafts[i] = drafts[i].WithEmployeeDialogue(null);
                NotifyGenerationScope();
                GenerationMessage = "候補のセリフを消去しました。画像用タグと画像生成の指定は保持しています。";
            }, () => CanEditEmployee && !IsGenerating && Current.TextDrafts.Any(d => d.HasEmployeeDialogue));
            UseDraft = new RelayCommand<SceneTextDraft>(ApplyDraft,
                draft => CanEditEmployee && !IsGenerating && draft?.HasEmployeeDialogue == true && Current.TextDrafts.Contains(draft));
            QueueImageDraft = new RelayCommand<SceneTextDraft>(draft =>
            {
                if (!QueueImageDraft.CanExecute(draft)) return;
                if (string.IsNullOrWhiteSpace(draft.ImagePrompt))
                {
                    GenerationMessage = "画像プロンプトを入力してください。";
                    return;
                }
                Current.QueuedImageDraftId = draft.Id;
                NotifyGenerationScope();
                GenerationMessage = "画像生成に使う案を指定しました。「画像生成」タブで文章候補の一括対象を確認できます。";
            }, draft => CanEditEmployee && !IsGenerating && Current.TextDrafts.Contains(draft));
            UnqueueImageDraft = new RelayCommand(() =>
            {
                if (!UnqueueImageDraft.CanExecute(null)) return;
                Current.QueuedImageDraftId = null;
                NotifyGenerationScope();
            }, () => CanEditEmployee && !IsGenerating && Current.QueuedImageDraftId != null);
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
            OnPropertyChanged(nameof(CanSelectNarrationMode));
            OnPropertyChanged(nameof(DraftSummary));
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

        public Task GenerateDraftsAsync() => GenerateDrafts.CanExecute(null)
            ? GenerateAsync(false) : Task.CompletedTask;

        public Task GenerateBatchAsync() => GenerateBatch.CanExecute(null)
            ? GenerateAsync(true) : Task.CompletedTask;

        private async Task GenerateAsync(bool batch, BatchReferencePreview preview = null)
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

            var referencePrompt = "";
            if (!batch && !TryBuildReferencePrompt(out referencePrompt)) return;

            // Confirm the referenced character and interaction are saved before creating checkpoints.
            if (batch && !TrySave())
            {
                GenerationMessage = "一括生成を開始できません：" + Message;
                return;
            }

            if (preview != null)
            {
                try { preview.Save(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    GenerationMessage = "参考文設定または元の候補を保存できません。" + ex.Message;
                    return;
                }
            }
            var character = owner.SelectedCharacter;
            var interaction = owner.InteractionList.SelectedInteraction;
            var scope = $"{character.Name} / {interaction.Name}";
            var cells = batch ? owner.Matrix.Cells.ToArray() : new[] { owner.Matrix.SelectedCell };
            var replacing = preview?.Replacing == true;
            var held = preview?.Rows.Count(row => row.Held) ?? 0;
            if (preview != null)
                cells = cells.Where(cell => preview.Prompts.ContainsKey((cell.Action.Id, cell.Reaction.Id))).ToArray();
            var targets = cells.Select(cell =>
            {
                var entry = GetOrCreateEntry(character.Id, interaction.Id, cell);
                var prompt = preview?.Prompts[(cell.Action.Id, cell.Reaction.Id)] ?? referencePrompt;
                var scene = DescribeScene(character, interaction, cell, entry) + prompt;
                return (entry, cell.Label, scene, hasReference: prompt.Length > 0);
            }).Where(target => replacing || MissingDrafts(target.entry) > 0).ToArray();

            var targetCell = Current;
            ICommand retry = preview == null ? (batch ? GenerateBatch : GenerateDrafts)
                : new RelayCommand(() => ReviewEmployeeBatch?.Invoke(replacing ? TextBatchMode.Resume : TextBatchMode.Missing),
                    () => ReviewEmployeeBatch != null && !IsGenerating && (replacing || GenerateBatch.CanExecute(null)));
            using var run = EmployeeReport.Start(batch, () => EmployeeCell != null &&
                (batch ? EmployeeCell.CharacterId == targetCell.CharacterId &&
                    EmployeeCell.InteractionId == targetCell.InteractionId : EmployeeCell == targetCell),
                retry, retryLabel: preview == null ? null : "参考文と残りの対象を再確認");
            var generated = 0;
            var fatalError = "";
            using var cancellation = new CancellationTokenSource();
            void StopIfRoleChanged(object sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (character.CharacterType != Character.EmployeeType) cancellation.Cancel();
            }
            character.PropertyChanged += StopIfRoleChanged;
            generationCancellation = cancellation;
            NotifyGenerationScope();
            try
            {
                foreach (var (entry, label, scene, hasReference) in targets)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    var positions = replacing ? preview.Positions(entry.ActionId, entry.ReactionId) : null;
                    var missing = positions?.Length ?? MissingDrafts(entry);
                    for (var attempt = 0; attempt < missing; attempt++)
                    {
                        GenerationMessage = $"{scope}\n生成中：{label}（{attempt + 1}/{missing}）・追加 {generated} 案";
                        using var record = owner.ResponseHistory.Begin(
                            model, "従業員のセリフ", character.Name, $"{interaction.Name} / {label}", batch,
                            entry.CharacterId, entry.InteractionId, entry.ActionId, entry.ReactionId, cancellation.Token);
                        run.Track(record, attempt + 1);
                        SceneTextDraft draft;
                        try
                        {
                            var existing = entry.TextDrafts.Where(item => item.HasEmployeeDialogue).ToArray();
                            draft = await textClient.GenerateAsync(endpoint, model, scene, existing, cancellation.Token, record,
                                includeExistingInPrompt: !hasReference);
                        }
                        catch (TextGenerationException ex)
                        {
                            record.Reject(ex, ex.Category);
                            continue;
                        }
                        catch (Exception ex) when (ex is JsonException || ex is InvalidDataException)
                        {
                            record.Reject(ex, "必要項目なし");
                            continue;
                        }
                        catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
                        {
                            cancellation.Token.ThrowIfCancellationRequested();
                            fatalError = $"{label}：LLMへの接続または応答に失敗しました。接続先とモデルを確認してください。";
                            break;
                        }

                        cancellation.Token.ThrowIfCancellationRequested();
                        var blank = replacing ? entry.TextDrafts.ElementAtOrDefault(positions[attempt])
                            : entry.TextDrafts.FirstOrDefault(item => !item.HasEmployeeDialogue);
                        var index = replacing ? positions[attempt] : blank == null ? -1 : entry.TextDrafts.IndexOf(blank);
                        if (replacing && (!preview.Unchanged(entry.ActionId, entry.ReactionId, index, blank?.EmployeeDialogue)
                            || entry.TextDrafts.Any(d => d.EmployeeDialogue?.Trim() == draft.EmployeeDialogue)))
                        {
                            record.Reject(new InvalidDataException("候補が変更されたか、生成結果が重複しました。"));
                            continue;
                        }
                        var previousCount = entry.TextDrafts.Count;
                        if (blank != null)
                            entry.TextDrafts[index] = blank.WithEmployeeDialogue(draft.EmployeeDialogue);
                        else if (entry.TextDrafts.Count < DraftCount)
                        {
                            while (entry.TextDrafts.Count < index) entry.TextDrafts.Add(new SceneTextDraft());
                            entry.TextDrafts.Add(draft);
                        }
                        else
                        {
                            record.Reject(new InvalidDataException("候補欄に空きがありません。"));
                            break;
                        }
                        if (batch)
                        {
                            try { SaveEntries(); }
                            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                            {
                                record.SaveFailed(ex);
                                if (blank != null) entry.TextDrafts[index] = blank;
                                else while (entry.TextDrafts.Count > previousCount)
                                    entry.TextDrafts.RemoveAt(entry.TextDrafts.Count - 1);
                                fatalError = $"{label}：文章を保存できません。{ex.Message}";
                                break;
                            }
                        }
                        record.Added();
                        run.SetAddedSlot(blank == null ? entry.TextDrafts.Count : index + 1);
                        generated++;
                        NotifyGenerationScope();
                    }
                    if (fatalError.Length > 0) break;
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            finally
            {
                character.PropertyChanged -= StopIfRoleChanged;
                generationCancellation = null;
                NotifyGenerationScope();
            }

            var remaining = replacing ? targets.Sum(t => preview.Positions(t.entry.ActionId, t.entry.ReactionId).Length) - generated
                : targets.Sum(target => MissingDrafts(target.entry));
            var state = cancellation.IsCancellationRequested ? "中断しました。" : fatalError.Length > 0 ? "停止しました。" : "処理が完了しました。";
            GenerationMessage = $"{scope}　{state} 追加 {generated} 案・残り {remaining} 案"
                + (batch && generated > 0 ? "。生成した案を保存しました。" : "。")
                + (held > 0 ? $" 保留 {held} セル。" : "")
                + (remaining + held == 0 ? "" : replacing ? "「全セル再生成の続き」で未更新の案を再開できます。" : preview != null ? "再開は「参考文と対象を事前確認」から行えます。"
                    : "生成ボタンで不足分を再開できます。")
                + (fatalError.Length > 0 ? "\n" + fatalError : "");
        }

        private void ApplyDraft(SceneTextDraft draft)
        {
            if (!UseDraft.CanExecute(draft)) return;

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
            GenerationMessage = "従業員のセリフをパターンに反映しました。画像と組にするには、生成画像一覧で採用してください。";
        }
    }
}

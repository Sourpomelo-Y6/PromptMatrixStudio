using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class InteractionTextModel
    {
        private const int DraftCount = 3;
        private readonly LocalTextClient textClient = new LocalTextClient();
        private bool generating;
        private string generationMessage;

        public string TextServer { get; set; } = "http://127.0.0.1:8080/v1";
        public string TextModel { get; set; } = "";

        public string GenerationMessage
        {
            get => generationMessage;
            private set { generationMessage = value; OnPropertyChanged(); }
        }

        public ICommand GenerateDrafts { get; private set; }
        public ICommand ClearDrafts { get; private set; }
        public ICommand UseDraft { get; private set; }

        private void InitializeGeneration()
        {
            GenerateDrafts = new RelayCommand(async () => await GenerateDraftsAsync(),
                () => CanEdit && !generating && Current.TextDrafts.Count < DraftCount);
            ClearDrafts = new RelayCommand(() =>
            {
                Current.TextDrafts.Clear();
                GenerationMessage = "候補を消去しました。文章案を生成できます。";
            }, () => CanEdit && !generating && Current.TextDrafts.Count > 0);
            UseDraft = new RelayCommand<SceneTextDraft>(ApplyDraft,
                draft => CanEdit && !generating && Current.TextDrafts.Contains(draft));
        }

        public async Task GenerateDraftsAsync()
        {
            if (!GenerateDrafts.CanExecute(null)) return;
            var entry = Current;
            var character = owner.SelectedCharacter;
            var interaction = owner.InteractionList.SelectedInteraction;
            var cell = owner.Matrix.SelectedCell;
            var model = TextModel?.Trim();
            if (string.IsNullOrWhiteSpace(model))
            {
                GenerationMessage = "ローカルLLMのモデルIDを入力してください。";
                return;
            }

            Uri endpoint;
            try { endpoint = LocalTextClient.ResolveEndpoint(TextServer); }
            catch (ArgumentException ex) { GenerationMessage = ex.Message; return; }

            var scene = $"従業員：{character.Name}\n口調：{character.Voice}\n設定：{character.Description}"
                + $"\n交流：{interaction.Name} {interaction.Description}"
                + $"\n行動：{cell.Action.Label} {cell.Action.Prompt}"
                + $"\n反応：{cell.Reaction.Label} {cell.Reaction.Prompt}"
                + $"\nセルへの追加指示（画像に合わせる仕草など）：{entry.TextInstruction}";
            var target = $"{character.Name} / {interaction.Name} / {cell.Label}";
            var failures = 0;
            var lastFailure = "";
            generating = true;
            CommandManager.InvalidateRequerySuggested();
            try
            {
                var missing = DraftCount - entry.TextDrafts.Count;
                for (var attempt = 0; attempt < missing; attempt++)
                {
                    GenerationMessage = $"生成中（{attempt + 1}/{missing}） {target}";
                    try
                    {
                        var existing = entry.TextDrafts.Where(draft => draft.IsComplete).ToArray();
                        var draft = await textClient.GenerateAsync(endpoint, model, scene, existing);
                        entry.TextDrafts.Add(draft);
                    }
                    catch (Exception ex) when (ex is JsonException || ex is InvalidDataException)
                    {
                        failures++;
                        lastFailure = ex is JsonException ? "応答のJSON形式が不正です。" : ex.Message;
                    }
                    catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is IOException)
                    {
                        failures++;
                        lastFailure = "LLMへの接続または応答に失敗しました。接続先とモデルを確認してください。";
                        break;
                    }
                }
                GenerationMessage = $"{target} の候補は {entry.TextDrafts.Count}/{DraftCount} 案です。"
                    + (failures == 0 ? "" : $" {lastFailure} 生成ボタンで不足分を再試行できます。");
            }
            finally
            {
                generating = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void ApplyDraft(SceneTextDraft draft)
        {
            if (!draft.IsComplete)
            {
                GenerationMessage = "適用する案の5項目をすべて入力してください。";
                return;
            }

            Current.CustomerDialogue = draft.CustomerDialogue;
            Current.PlayerDialogue = draft.PlayerDialogue;
            Current.PreDialogueNarration = draft.PreDialogueNarration;
            Current.Narration = draft.Narration;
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

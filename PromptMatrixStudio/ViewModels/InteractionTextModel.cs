using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class InteractionTextModel : ObservableObject
    {
        private readonly MainWindowModel owner;
        private readonly string storagePath;
        private readonly Dictionary<string, CellText> entries = new Dictionary<string, CellText>();
        private bool loadFailed;
        private CellText current;
        private string message;
        public CellText Current { get => current; private set { current = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanEdit)); CommandManager.InvalidateRequerySuggested(); } }
        public bool CanEdit => Current != null && !loadFailed;
        public bool CanEditEmployee => CanEdit && owner.SelectedCharacter?.CharacterType == Character.EmployeeType
            && Current.CharacterId == owner.SelectedCharacter.Id;
        public CellText EmployeeCell => CanEditEmployee ? Current : null;
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public ICommand SaveTexts { get; }
        public ICommand AddDialogue { get; }
        public ICommand RemoveDialogue { get; }

        public InteractionTextModel(MainWindowModel owner, string path)
        {
            this.owner = owner;
            storagePath = StudioStorage.ResolveDataFile(path);
            SaveTexts = new RelayCommand(() => TrySave(), () => CanEdit);
            AddDialogue = new RelayCommand(() => EmployeeCell?.Dialogues.Add(new DialoguePattern()), () => CanEditEmployee);
            RemoveDialogue = new RelayCommand<DialoguePattern>(pattern => EmployeeCell?.Dialogues.Remove(pattern),
                pattern => CanEditEmployee && pattern != null && Current.Dialogues.Contains(pattern));
            try
            {
                if (File.Exists(storagePath))
                {
                    var loaded = JsonSerializer.Deserialize<List<CellText>>(File.ReadAllText(storagePath))
                        ?? throw new InvalidDataException("文章データが空です。");
                    foreach (var entry in loaded)
                    {
                        if (entry == null || string.IsNullOrWhiteSpace(entry.CharacterId) || string.IsNullOrWhiteSpace(entry.InteractionId)
                            || !InteractionAction.Ids.Contains(entry.ActionId) || !InteractionReaction.Ids.Contains(entry.ReactionId)
                            || (entry.Adoption != null && (!Guid.TryParseExact(entry.Adoption.CandidateId, "N", out _)
                                || string.IsNullOrWhiteSpace(entry.Adoption.Dialogue)))
                            || (entry.Adoption?.AdditionalText is SceneTextDraft[] extra && (extra.Length != 2
                                || extra.Any(draft => draft == null || !draft.HasEmployeeDialogue || !Guid.TryParseExact(draft.Id, "N", out _))))
                            || entry.BeforeSpeech?.IsValid() != true || entry.AfterSpeech?.IsValid() != true
                            || entry.PromptSettings == null
                            || entry.PromptSettings.ExcludedFeatureIds == null
                            || entry.PromptSettings.ExcludedFeatureIds.Any(string.IsNullOrWhiteSpace)
                            || entry.PromptSettings.ExcludedFeatureIds.Distinct().Count() != entry.PromptSettings.ExcludedFeatureIds.Count
                            || entry.Dialogues == null || entry.Dialogues.Any(pattern => pattern == null)
                            || entry.TextDrafts == null || entry.TextDrafts.Count > DraftCount
                            || entry.TextDrafts.Any(draft => draft == null || !Guid.TryParseExact(draft.Id, "N", out _))
                            || entry.TextDrafts.Select(draft => draft.Id).Distinct().Count() != entry.TextDrafts.Count
                            || (entry.QueuedImageDraftId != null && !entry.TextDrafts.Any(draft => draft.Id == entry.QueuedImageDraftId))
                            || !entries.TryAdd(Key(entry), entry))
                            throw new InvalidDataException("文章データのID・セリフ・採用設定が不正、または重複しています。");
                        entry.ImportLegacyDialogue();
                        entry.BeforeSpeech.ImportLegacyPatterns();
                        entry.AfterSpeech.ImportLegacyPatterns();
                    }
                }
                Message = "Matrixの選択セルに対応する文章です。セルを切り替えても編集中の文章は保持されます。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "文章の読み込みに失敗しました。保存データを確認して再起動してください：" + ex.Message;
            }
            foreach (var slot in References)
                slot.PropertyChanged += (_, _) => OnPropertyChanged(nameof(ReferenceSummary));
            InitializeGeneration();
            owner.Matrix.PropertyChanged += SelectionChanged;
            owner.Matrix.Cells.CollectionChanged += (_, _) => NotifyGenerationScope();
            SelectCell();
        }

        public CellPromptSettings GetPromptSettings(string characterId, string interactionId, string actionId, string reactionId)
        {
            if (loadFailed) throw new InvalidDataException("セル設定の読み込みに失敗しています。「従業員のセリフ」タブを確認してください。");
            var key = Key(characterId, interactionId, actionId, reactionId);
            return entries.TryGetValue(key, out var entry) ? entry.PromptSettings : new CellPromptSettings();
        }

        public SceneTextDraft FindQueuedImageDraft(GenerationCandidate target)
        {
            if (loadFailed) throw new InvalidDataException("文章データの読込エラーを解消してください。");
            var key = Key(target.CharacterId, target.InteractionId, target.ActionId, target.ReactionId);
            return entries.TryGetValue(key, out var entry)
                ? entry.TextDrafts.FirstOrDefault(draft => draft.Id == entry.QueuedImageDraftId)
                : null;
        }

        public AdoptedScene FindAdoption(PackageCell cell) => FindCellText(cell)?.Adoption;

        internal CellText FindCellText(PackageCell cell)
        {
            if (loadFailed) throw new InvalidDataException("文章データの読込エラーを解消してください。");
            return entries.TryGetValue(cell.Key, out var entry) ? entry : null;
        }

        private static string Key(CellText entry) => Key(entry.CharacterId, entry.InteractionId, entry.ActionId, entry.ReactionId);
        private static string Key(string characterId, string interactionId, string actionId, string reactionId)
            => JsonSerializer.Serialize(new[] { characterId, interactionId, actionId, reactionId });
        private void SelectionChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MatrixModel.SelectedCell)) SelectCell();
        }
        private Character narrationCharacter;
        public NarrationEditor[] NarrationEditors { get; private set; } = Array.Empty<NarrationEditor>();

        private void RoleChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Character.CharacterType)) RefreshEditors();
        }

        private void RefreshEditors()
        {
            BindDraftSlots();
            EmployeeReport.Refresh();
            NarrationBatchReport.Refresh();
            ResetReferencesIfTargetChanged();
            OnPropertyChanged(nameof(CanEditEmployee));
            OnPropertyChanged(nameof(EmployeeCell));
            NotifyGenerationScope();
            foreach (var draft in NarrationEditors.SelectMany(editor => editor.Drafts))
                draft.PropertyChanged -= NarrationDraftChanged;
            NarrationEditors = Current != null && narrationCharacter?.CharacterType == Character.EmployeeType
                ? new[]
                {
                    new NarrationEditor(this, true, Current),
                    new NarrationEditor(this, false, Current)
                }
                : Array.Empty<NarrationEditor>();
            foreach (var draft in NarrationEditors.SelectMany(editor => editor.Drafts))
                draft.PropertyChanged += NarrationDraftChanged;
            OnPropertyChanged(nameof(NarrationScope));
            OnPropertyChanged(nameof(NarrationEditors));
        }

        private void SelectCell()
        {
            if (narrationCharacter != null) narrationCharacter.PropertyChanged -= RoleChanged;
            narrationCharacter = owner.SelectedCharacter;
            if (narrationCharacter != null) narrationCharacter.PropertyChanged += RoleChanged;
            Current = loadFailed || !owner.Matrix.HasCell ? null :
                GetOrCreateEntry(owner.SelectedCharacter.Id, owner.InteractionList.SelectedInteraction.Id, owner.Matrix.SelectedCell);
            RefreshEditors();
        }

        private CellText GetOrCreateEntry(string characterId, string interactionId, MatrixCell cell)
        {
            var entry = new CellText { CharacterId = characterId, InteractionId = interactionId,
                ActionId = cell.Action.Id, ReactionId = cell.Reaction.Id };
            var key = Key(entry);
            if (!entries.TryGetValue(key, out var existing))
            {
                entry.Dialogues.Add(new DialoguePattern());
                entries.Add(key, existing = entry);
            }
            return existing;
        }
        private void SaveEntries()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
            var temporaryPath = storagePath + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(entries.Values.ToList(), new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporaryPath, storagePath, true);
        }

        public bool TrySave()
        {
            if (!CanEdit) return false;
            try
            {
                // Newly added characters and interactions need their IDs saved as well.
                if (!owner.TrySave()) { Message = owner.Message; return false; }
                if (!owner.InteractionList.TrySave()) { Message = owner.InteractionList.Message; return false; }
                SaveEntries();
                Message = "すべての編集中セルの文章・項目の除外設定と、キャラクター・交流の設定を保存しました。";
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Message = "文章の保存に失敗しました：" + ex.Message;
                return false;
            }
        }
    }
}

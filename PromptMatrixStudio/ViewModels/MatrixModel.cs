using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    public class MatrixCell
    {
        public InteractionAction Action { get; }
        public InteractionReaction Reaction { get; }
        public string Label => Action.Label + " × " + Reaction.Label;
        public MatrixCell(InteractionAction action, InteractionReaction reaction) { Action = action; Reaction = reaction; }
    }

    public class MatrixModel : ObservableObject
    {
        private readonly MainWindowModel owner;
        private Character character;
        private InteractionType interaction;
        private readonly List<Feature> watchedFeatures = new List<Feature>();
        private ObservableCollection<string> assignedFeatureIds;
        private readonly List<INotifyPropertyChanged> watched = new List<INotifyPropertyChanged>();
        public ObservableCollection<FeaturePromptChoice> FeaturePromptChoices { get; } =
            new ObservableCollection<FeaturePromptChoice>();
        public ObservableCollection<MatrixCell> Cells { get; } = new ObservableCollection<MatrixCell>();
        private MatrixCell selectedCell;
        public MatrixCell SelectedCell
        {
            get => selectedCell;
            set { selectedCell = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasCell)); RefreshPrompt(); }
        }
        private InteractionTextModel textModel;
        private CellPromptSettings promptSettings;
        public CellPromptSettings PromptSettings => promptSettings;

        public void BindTextModel(InteractionTextModel textModel)
        {
            this.textModel = textModel;
            textModel.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == nameof(InteractionTextModel.Current))
                    SelectPromptSettings(textModel);
            };
            SelectPromptSettings(textModel);
        }

        private void SelectPromptSettings(InteractionTextModel textModel)
        {
            if (promptSettings != null)
            {
                promptSettings.PropertyChanged -= ItemChanged;
                promptSettings.ExcludedFeatureIds.CollectionChanged -= ExcludedFeaturesChanged;
            }
            promptSettings = textModel.Current?.PromptSettings;
            if (promptSettings != null)
            {
                promptSettings.PropertyChanged += ItemChanged;
                promptSettings.ExcludedFeatureIds.CollectionChanged += ExcludedFeaturesChanged;
            }
            RefreshFeaturePromptChoices();
            OnPropertyChanged(nameof(PromptSettings));
            RefreshPrompt();
        }

        public GenerationCandidate CaptureGenerationTarget()
        {
            if (!HasCell || promptSettings == null)
                throw new System.InvalidOperationException("生成するセルを選択してください。");
            return CaptureTarget(SelectedCell, promptSettings);
        }

        public IReadOnlyList<GenerationCandidate> CaptureBatchTargets()
        {
            if (!HasCell || textModel == null)
                throw new System.InvalidOperationException("一括生成するキャラクターと交流を選択してください。");
            return Cells.Select(cell => CaptureTarget(cell,
                textModel.GetPromptSettings(character.Id, interaction.Id, cell.Action.Id, cell.Reaction.Id))).ToArray();
        }

        public IReadOnlyList<GenerationCandidate> CaptureQueuedTextImageTargets()
        {
            var targets = new List<GenerationCandidate>();
            foreach (var target in CaptureBatchTargets())
            {
                var draft = textModel.FindQueuedImageDraft(target);
                if (draft == null) continue;
                if (string.IsNullOrWhiteSpace(draft.ImagePrompt))
                    throw new System.IO.InvalidDataException("画像プロンプトが空です：" + target.CellLabel);
                target.SourceTextDraftId = draft.Id;
                target.SourceImagePrompt = draft.ImagePrompt.Trim();
                target.SourceEmployeeDialogue = draft.EmployeeDialogue;
                target.Positive = string.Join(", ", new[] { target.Positive, target.SourceImagePrompt }
                    .Where(text => !string.IsNullOrWhiteSpace(text)));
                targets.Add(target);
            }
            return targets;
        }

        private GenerationCandidate CaptureTarget(MatrixCell cell, CellPromptSettings settings)
        {
            return new GenerationCandidate
            {
                Positive = ComposePrompt(cell, settings),
                CharacterId = character.Id, CharacterName = character.Name,
                InteractionId = interaction.Id, InteractionName = interaction.Name,
                ActionId = cell.Action.Id, ReactionId = cell.Reaction.Id,
                CellLabel = cell.Label,
                PromptSettings = System.Text.Json.JsonSerializer.Deserialize<CellPromptSettings>(
                    System.Text.Json.JsonSerializer.Serialize(settings)),
                FeatureIds = character.FeatureIds.ToArray()
            };
        }

        public bool HasCell => character != null && SelectedCell != null;
        public string CombinedPrompt => !HasCell ? "" : ComposePrompt(SelectedCell, promptSettings);

        private string ComposePrompt(MatrixCell cell, CellPromptSettings settings) => string.Join(", ",
            new[]
            {
                settings?.IncludeCommon != false ? character.Prompt : "",
                settings?.IncludeHair != false ? character.HairPrompt : "",
                settings?.IncludeEyes != false ? character.EyesPrompt : "",
                settings?.IncludeChest != false ? character.ChestPrompt : "",
                settings?.IncludeBody != false ? character.BodyPrompt : ""
            }
                .Concat(owner.FeatureList.Features
                    .Where(feature => character.FeatureIds.Contains(feature.Id)
                        && settings?.ExcludedFeatureIds.Contains(feature.Id) != true)
                    .Select(feature => feature.ImagePrompt))
                .Concat(new[] { cell.Reaction.Prompt, cell.Action.Prompt })
                .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));
        public string Hint => character == null || interaction == null
            ? "キャラクターと交流を選択してください。" : "セルを選び、プロンプトを入力してください。保存は各保存ボタンで行います。";

        public MatrixModel(MainWindowModel owner)
        {
            this.owner = owner;
            owner.PropertyChanged += OwnerChanged;
            owner.InteractionList.PropertyChanged += OwnerChanged;
            owner.FeatureList.Features.CollectionChanged += FeatureCatalogChanged;
            WatchFeatureCatalog();
            Synchronize();
        }

        private void FeatureCatalogChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            WatchFeatureCatalog();
            RefreshFeaturePromptChoices();
            RefreshPrompt();
        }

        private void WatchFeatureCatalog()
        {
            foreach (var feature in watchedFeatures) feature.PropertyChanged -= ItemChanged;
            watchedFeatures.Clear();
            foreach (var feature in owner.FeatureList.Features)
            {
                watchedFeatures.Add(feature);
                feature.PropertyChanged += ItemChanged;
            }
        }

        private void RefreshFeaturePromptChoices()
        {
            FeaturePromptChoices.Clear();
            if (character == null || promptSettings == null) return;
            foreach (var feature in owner.FeatureList.Features.Where(f => character.FeatureIds.Contains(f.Id)))
                FeaturePromptChoices.Add(new FeaturePromptChoice(feature, promptSettings));
        }

        private void ExcludedFeaturesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            RefreshFeaturePromptChoices();
            RefreshPrompt();
        }

        private void AssignedFeaturesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            RefreshFeaturePromptChoices();
            RefreshPrompt();
        }
        private void OwnerChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainWindowModel.SelectedCharacter)
                || e.PropertyName == nameof(InteractionListModel.SelectedInteraction)) Synchronize();
        }
        private void Synchronize()
        {
            foreach (var item in watched) item.PropertyChanged -= ItemChanged;
            watched.Clear();
            if (assignedFeatureIds != null) assignedFeatureIds.CollectionChanged -= AssignedFeaturesChanged;
            character = owner.SelectedCharacter;
            assignedFeatureIds = character?.FeatureIds;
            if (assignedFeatureIds != null) assignedFeatureIds.CollectionChanged += AssignedFeaturesChanged;
            interaction = owner.InteractionList.SelectedInteraction;
            Watch(character);
            if (interaction != null)
            {
                foreach (var action in interaction.Actions) Watch(action);
                foreach (var reaction in interaction.Reactions) Watch(reaction);
            }
            RebuildCells();
            OnPropertyChanged(nameof(Hint));
        }
        private void Watch(INotifyPropertyChanged item)
        {
            if (item == null) return;
            watched.Add(item);
            item.PropertyChanged += ItemChanged;
        }
        private void ItemChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(InteractionAction.Enabled)) RebuildCells();
            else RefreshPrompt();
        }
        private void RebuildCells()
        {
            var previous = SelectedCell;
            Cells.Clear();
            if (interaction != null)
                foreach (var cell in EnabledCells(interaction)) Cells.Add(cell);
            SelectedCell = Cells.FirstOrDefault(c => c.Action == previous?.Action && c.Reaction == previous?.Reaction)
                ?? Cells.FirstOrDefault();
        }
        internal static IEnumerable<MatrixCell> EnabledCells(InteractionType interaction) =>
            from action in interaction.Actions
            where action.Enabled
            from reaction in interaction.Reactions
            select new MatrixCell(action, reaction);
        private void RefreshPrompt() => OnPropertyChanged(nameof(CombinedPrompt));
    }
}

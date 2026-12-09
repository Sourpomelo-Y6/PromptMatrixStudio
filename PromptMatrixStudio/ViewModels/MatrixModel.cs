using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
        private readonly List<INotifyPropertyChanged> watched = new List<INotifyPropertyChanged>();
        public ObservableCollection<MatrixCell> Cells { get; } = new ObservableCollection<MatrixCell>();
        private MatrixCell selectedCell;
        public MatrixCell SelectedCell
        {
            get => selectedCell;
            set { selectedCell = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasCell)); RefreshPrompt(); }
        }
        public bool HasCell => character != null && SelectedCell != null;
        public string CombinedPrompt => !HasCell ? "" : string.Join(", ",
            new[]
            {
                character.Prompt, character.HairPrompt, character.EyesPrompt,
                character.ChestPrompt, character.BodyPrompt,
                SelectedCell.Reaction.Prompt, SelectedCell.Action.Prompt
            }
                .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));
        public string Hint => character == null || interaction == null
            ? "キャラクターと交流を選択してください。" : "セルを選び、プロンプトを入力してください。保存は各保存ボタンで行います。";

        public MatrixModel(MainWindowModel owner)
        {
            this.owner = owner;
            owner.PropertyChanged += OwnerChanged;
            owner.InteractionList.PropertyChanged += OwnerChanged;
            Synchronize();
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
            character = owner.SelectedCharacter;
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
                foreach (var action in interaction.Actions.Where(a => a.Enabled))
                    foreach (var reaction in interaction.Reactions)
                        Cells.Add(new MatrixCell(action, reaction));
            SelectedCell = Cells.FirstOrDefault(c => c.Action == previous?.Action && c.Reaction == previous?.Reaction)
                ?? Cells.FirstOrDefault();
        }
        private void RefreshPrompt() => OnPropertyChanged(nameof(CombinedPrompt));
    }
}

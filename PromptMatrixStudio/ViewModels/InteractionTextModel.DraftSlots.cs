using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Specialized;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    public sealed class EmployeeDraftSlot : ObservableObject
    {
        private readonly CellText cell;
        private readonly int index;
        private readonly Action countChanged;

        public SceneTextDraft Draft { get; private set; }
        public string Title => $"第{index + 1}案";
        public string Status => Draft?.HasEmployeeDialogue == true ? "入力済み" : "未生成";

        internal EmployeeDraftSlot(CellText cell, int index, Action countChanged)
        {
            this.cell = cell;
            this.index = index;
            this.countChanged = countChanged;
            Refresh();
        }

        internal void Refresh()
        {
            var next = cell.TextDrafts.ElementAtOrDefault(index);
            if (next == Draft) return;
            Draft = next;
            OnPropertyChanged(nameof(Draft));
            OnPropertyChanged(nameof(EmployeeDialogue));
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(ImagePrompt));
            OnPropertyChanged(nameof(Status));
        }

        // Only materialize missing positions when an edit needs them. Preserve the
        // slot number even if the user starts with the third line or its image tags.
        private void AddDraft(SceneTextDraft draft)
        {
            while (cell.TextDrafts.Count < index) cell.TextDrafts.Add(new SceneTextDraft());
            cell.TextDrafts.Add(draft);
        }

        public string Text { get => EmployeeDialogue; set => EmployeeDialogue = value; }

        public string EmployeeDialogue
        {
            get => Draft?.EmployeeDialogue ?? "";
            set
            {
                if (EmployeeDialogue == value) return;
                if (Draft == null)
                {
                    AddDraft(new SceneTextDraft { EmployeeDialogue = value });
                    return;
                }
                var filled = Draft.HasEmployeeDialogue;
                Draft.EmployeeDialogue = value;
                OnPropertyChanged(nameof(Text));
                if (filled == Draft.HasEmployeeDialogue) return;
                OnPropertyChanged(nameof(Status));
                countChanged();
            }
        }

        public string ImagePrompt
        {
            get => Draft?.ImagePrompt ?? "";
            set
            {
                if (ImagePrompt == value) return;
                if (Draft == null) AddDraft(new SceneTextDraft { ImagePrompt = value });
                else Draft.ImagePrompt = value;
            }
        }
    }

    public partial class InteractionTextModel
    {
        private CellText slotCell;
        public EmployeeDraftSlot[] DraftSlots { get; private set; } = Array.Empty<EmployeeDraftSlot>();
        public string DraftSummary
        {
            get
            {
                if (EmployeeCell == null) return "";
                int remaining = MissingDrafts(EmployeeCell);
                return $"このセル　入力済み {DraftCount - remaining}/{DraftCount}案・残り{remaining}案";
            }
        }

        private void BindDraftSlots()
        {
            if (slotCell == EmployeeCell) return;
            if (slotCell != null) slotCell.TextDrafts.CollectionChanged -= DraftsChanged;
            slotCell = EmployeeCell;
            DraftSlots = slotCell == null ? Array.Empty<EmployeeDraftSlot>() :
                Enumerable.Range(0, DraftCount).Select(i => new EmployeeDraftSlot(slotCell, i, NotifyGenerationScope)).ToArray();
            if (slotCell != null) slotCell.TextDrafts.CollectionChanged += DraftsChanged;
            OnPropertyChanged(nameof(DraftSlots));
        }

        private void DraftsChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            foreach (var slot in DraftSlots) slot.Refresh();
            NotifyGenerationScope();
        }
    }
}

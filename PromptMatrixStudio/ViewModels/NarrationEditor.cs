using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public record LegacyNarration(string Source, string Text);

    public partial class NarrationEditor : ObservableObject
    {
        private readonly CellText cell;
        private readonly NarrationSet set;
        public ICommand CopyLegacy { get; }
        public ICommand RegenerateCell { get; }
        public ICommand UndoCellRegeneration { get; }
        internal DraftReplacement LastReplacement { get; set; }
        internal DraftReplacement Snapshot() => new DraftReplacement(set);
        public LegacyNarration[] LegacyLines { get; private set; }
        private string message;
        public bool BeforeSpeech { get; }
        public string Title => BeforeSpeech ? "発言前の描写" : "発言後の描写";
        public string TextInstruction
        {
            get => set.TextInstruction;
            set { set.TextInstruction = value; OnPropertyChanged(); }
        }
        public TextPatterns Patterns => set.Patterns;
        public DialoguePattern[] Drafts => set.Drafts;
        public GenerationReport Report { get; } = new();
        public string DraftSummary => GenerationReport.CountLabel(Drafts);
        internal void RefreshCount() => OnPropertyChanged(nameof(DraftSummary));
        public string[] Adopted => set.Adopted;
        public string Message { get => message; internal set { message = value; OnPropertyChanged(); } }
        public ICommand AdoptOne { get; }
        public ICommand AdoptThree { get; }
        public ICommand ClearAdoption { get; }

        internal NarrationEditor(InteractionTextModel owner, bool beforeSpeech, CellText cell)
        {
            BeforeSpeech = beforeSpeech;
            this.cell = cell;
            set = beforeSpeech ? cell.BeforeSpeech : cell.AfterSpeech;
            this.owner = owner;
            bool CanRegenerate() => owner.CanSelectNarrationMode && owner.NarrationEditors.Contains(this);
            RegenerateCell = new RelayCommand(async () => await owner.RegenerateNarrationAsync(this), CanRegenerate);
            UndoCellRegeneration = new RelayCommand(() =>
            {
                if (!UndoCellRegeneration.CanExecute(null)) return;
                var restore = LastReplacement;
                LastReplacement = null;
                Message = $"再生成前の本文を{restore.Restore()}案戻しました。変更済みの枠は保持しました。保存してください。";
            }, () => CanRegenerate() && LastReplacement != null && LastReplacement.Indices.Any(LastReplacement.CanRestore));
            InitializeReferences();
            RefreshLegacyLines();
            CopyLegacy = new RelayCommand<LegacyNarration>(CopyLine, line => line != null);
            AdoptOne = new RelayCommand<DialoguePattern>(draft => Adopt(new[] { draft.Text.Trim() }),
                draft => draft != null && Drafts.Contains(draft) && !string.IsNullOrWhiteSpace(draft.Text));
            AdoptThree = new RelayCommand(() =>
            {
                var lines = Drafts.Select(draft => draft.Text?.Trim()).ToArray();
                if (lines.Any(string.IsNullOrWhiteSpace) || lines.Distinct().Count() != 3)
                    Message = "異なる文章を3案入力してください。";
                else Adopt(lines);
            });
            ClearAdoption = new RelayCommand(() => Adopt(Array.Empty<string>()), () => Adopted.Length > 0);
        }

        private LegacyNarration[] ReadLegacyLines()
        {
            var lines = new List<LegacyNarration>();
            void Add(string source, string before, string after)
            {
                var text = BeforeSpeech ? before : after;
                if (!string.IsNullOrWhiteSpace(text)) lines.Add(new LegacyNarration(source, text.Trim()));
            }

            Add("旧入力欄", cell.PreDialogueNarration, cell.Narration);
            int index = 1;
            foreach (var draft in cell.TextDrafts)
                Add($"候補 {index++}", draft.PreDialogueNarration, draft.Narration);
            if (cell.Adoption != null)
            {
                Add("採用済み 1", cell.Adoption.PreDialogueNarration, cell.Adoption.Narration);
                index = 2;
                foreach (var draft in cell.Adoption.AdditionalText ?? Array.Empty<SceneTextDraft>())
                    Add($"採用済み {index++}", draft.PreDialogueNarration, draft.Narration);
            }
            return lines.ToArray();
        }

        public void RefreshLegacyLines()
        {
            LegacyLines = ReadLegacyLines();
            OnPropertyChanged(nameof(LegacyLines));
        }

        private void CopyLine(LegacyNarration line)
        {
            if (!LegacyLines.Any(item => ReferenceEquals(item, line)) || !ReadLegacyLines().Contains(line))
            {
                RefreshLegacyLines();
                Message = "コピー元を確認して選び直してください。";
                return;
            }
            if (Drafts.Select(d => d.Text).Concat(Adopted).Any(text => text?.Trim() == line.Text))
            {
                Message = "同じ文章が候補または採用済みの文章にあります。";
                return;
            }
            var slot = Drafts.FirstOrDefault(d => string.IsNullOrWhiteSpace(d.Text));
            if (slot == null)
            {
                Message = "候補が3案あります。コピーするには空欄を作ってください。";
                return;
            }
            slot.Text = line.Text;
            Message = "候補にコピーしました。保存してください。";
        }

        private void Adopt(string[] lines)
        {
            set.Adopted = lines;
            OnPropertyChanged(nameof(Adopted));
            Message = lines.Length == 0 ? "採用を解除しました。" : $"{lines.Length}案を採用しました。";
        }
    }
}

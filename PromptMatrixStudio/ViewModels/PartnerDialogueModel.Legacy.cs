using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public record LegacyPartnerLine(string Source, string Role, string Text);

    public partial class InteractionTextModel
    {
        internal IEnumerable<LegacyPartnerLine> LegacyLines(string employeeId, PartnerDialogue target)
        {
            if (loadFailed || employeeId == null || target == null ||
                !entries.TryGetValue(Key(employeeId, target.InteractionId, target.ActionId, target.ReactionId), out var cell))
                return Array.Empty<LegacyPartnerLine>();

            var lines = new List<LegacyPartnerLine>();
            void Add(string source, string customer, string player)
            {
                if (!string.IsNullOrWhiteSpace(customer)) lines.Add(new LegacyPartnerLine(source, "お客", customer.Trim()));
                if (!string.IsNullOrWhiteSpace(player)) lines.Add(new LegacyPartnerLine(source, "プレイヤー", player.Trim()));
            }

            Add("交流文章", cell.CustomerDialogue, cell.PlayerDialogue);
            int index = 1;
            foreach (var draft in cell.TextDrafts)
                Add($"候補 {index++}", draft.CustomerDialogue, draft.PlayerDialogue);
            if (cell.Adoption != null)
            {
                Add("採用済み 1", cell.Adoption.CustomerDialogue, cell.Adoption.PlayerDialogue);
                index = 2;
                foreach (var draft in cell.Adoption.AdditionalText ?? Array.Empty<SceneTextDraft>())
                    Add($"採用済み {index++}", draft.CustomerDialogue, draft.PlayerDialogue);
            }
            return lines;
        }
    }

    public partial class PartnerDialogueModel
    {
        private Character sourceEmployee;
        public IEnumerable<Character> SourceEmployees => owner.Characters.Where(c => c.CharacterType == Character.EmployeeType);
        public Character SourceEmployee
        {
            get => sourceEmployee;
            set
            {
                if (value == sourceEmployee || (value != null && !SourceEmployees.Contains(value))) return;
                sourceEmployee = value;
                OnPropertyChanged();
                RefreshLegacyLines();
            }
        }

        public ICommand CopyLegacyLine { get; private set; }
        public LegacyPartnerLine[] LegacyLines { get; private set; } = Array.Empty<LegacyPartnerLine>();
        public string LegacyHint => SourceEmployee == null ? "コピー元の従業員を選んでください。"
            : Current == null ? "コピー先の相手と場面を選んでください。"
            : LegacyLines.Length == 0 ? "この場面にコピーできるセリフはありません。"
            : $"コピー先：{SelectedPartner.Name}（候補の最初の空欄に追加）";

        public void RefreshLegacyLines()
        {
            LegacyLines = owner.InteractionText.LegacyLines(SourceEmployee?.Id, Current).ToArray();
            OnPropertyChanged(nameof(LegacyLines));
            OnPropertyChanged(nameof(LegacyHint));
        }

        private void CopyLine(LegacyPartnerLine line)
        {
            if (generation != null || Current == null || line == null) return;
            if (!LegacyLines.Any(item => ReferenceEquals(item, line)) ||
                !owner.InteractionText.LegacyLines(SourceEmployee?.Id, Current).Contains(line))
            {
                RefreshLegacyLines();
                Message = "コピー元が変わりました。一覧から選び直してください。";
                return;
            }
            if (ExistingLines(Current).Contains(line.Text))
            {
                Message = "同じセリフが候補または採用済みの文章にあります。";
                return;
            }
            var slot = Current.Drafts.FirstOrDefault(d => string.IsNullOrWhiteSpace(d.Text));
            if (slot == null)
            {
                Message = "候補が3案あります。コピーするには候補に空欄を作ってください。";
                return;
            }
            slot.Text = line.Text;
            Message = $"{SelectedPartner.Name} の候補にコピーしました。相手のセリフを保存してください。";
        }
    }
}

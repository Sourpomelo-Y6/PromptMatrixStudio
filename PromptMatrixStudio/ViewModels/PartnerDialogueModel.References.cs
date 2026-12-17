using PromptMatrixStudio.Models;
using System;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    public partial class PartnerDialogueModel : IDialogueReferences
    {
        private readonly DialogueReference voiceSample = new("口調の見本", "本人の一人称・語尾・敬語だけを参考にし、出来事は引き継がない。", sharedSample: true);
        private readonly DialogueReference intentSample = new("別の相手の発言", "別のお客やプレイヤーの発言の意図を本人の性格と口調で言い換える。");
        private readonly DialogueReference employeeLine = new("従業員のセリフ", "この後に従業員がこう答えられるような発言を作る。返答を知っているようには話さない。");
        private readonly DialogueReference beforeLine = new("発言前の描写", "相手の発言後、従業員が話す直前の様子。すでに起きたこととして扱わない。");
        private readonly DialogueReference afterLine = new("発言後の描写", "従業員の発言後の展開。流れを合わせ、結果は先取りしない。");
        private string referenceRole;

        public DialogueReference[] References => new[] { voiceSample, intentSample, employeeLine, beforeLine, afterLine };
        public string ReferenceHeading => "話し方と発言内容";
        public string ReferenceSummary => DialogueReference.Summary(References);

        private void ResetReferencesIfTargetChanged(PartnerDialogue previous)
        {
            if (previous == Current && referenceRole == SelectedPartner?.PartnerRole) return;
            referenceRole = SelectedPartner?.PartnerRole;
            foreach (var slot in References) slot.Select(null);
        }

        public ReferenceLine[] ReferenceOptions(DialogueReference slot)
        {
            if (Current == null || !References.Contains(slot)) return Array.Empty<ReferenceLine>();
            if (slot == voiceSample || slot == intentSample)
                return owner.InteractionText.CollectReferences(ReferenceKind.Partner,
                    c => slot == voiceSample ? c.Id == Current.PartnerId : c.Id != Current.PartnerId);

            var kind = slot == beforeLine ? ReferenceKind.Before :
                slot == afterLine ? ReferenceKind.After : ReferenceKind.Employee;
            return owner.InteractionText.CollectReferences(kind, _ => true);
        }

        public bool SelectReference(DialogueReference slot, ReferenceLine line)
        {
            if (line == null || !ReferenceOptions(slot).Contains(line)) return false;
            slot.Select(line);
            return true;
        }
    }
}

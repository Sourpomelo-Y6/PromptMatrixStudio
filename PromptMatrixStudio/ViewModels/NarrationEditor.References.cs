using System;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    public partial class NarrationEditor : IDialogueReferences
    {
        private readonly InteractionTextModel owner;
        private DialogueReference employeeLine;
        private readonly DialogueReference beforeStyle = new("発言前の描写の文体", "文の長さや語彙、視点だけを参考にし、人物や出来事を引き継がない。", sharedSample: true);
        private readonly DialogueReference afterStyle = new("発言後の描写の文体", "描写の調子やリズムだけを参考にし、人物や出来事を引き継がない。", sharedSample: true);
        private readonly DialogueReference partnerLine = new("相手の発言", "従業員が発言する前の会話の流れを踏まえ、相手を特定しない。");
        public DialogueReference[] References { get; private set; }
        public string ReferenceHeading => "文体の見本";
        public string ReferenceSummary => "参考にする文章（単一セルのみ）　" +
            (References.Any(r => r.Selected != null) ? $"{References.Count(r => r.Selected != null)}件選択中" : "参考なし");

        private void InitializeReferences()
        {
            employeeLine = new DialogueReference("従業員のセリフ", BeforeSpeech
                ? "この発言につながる直前の仕草や感情を描き、発言内容を先取りしない。"
                : "この発言の直後に続く動作や変化を描く。");
            var opposite = BeforeSpeech
                ? new DialogueReference("発言後の描写", "発言後の描写と矛盾しないようにし、後の出来事は先取りしない。")
                : new DialogueReference("発言前の描写", "発言前の状態から自然につなげ、同じ動作を繰り返さない。");
            References = new[] { beforeStyle, afterStyle, employeeLine, partnerLine, opposite };
            foreach (var slot in References)
                slot.PropertyChanged += (_, _) => OnPropertyChanged(nameof(ReferenceSummary));
        }

        public ReferenceLine[] ReferenceOptions(DialogueReference slot)
        {
            if (!owner.NarrationEditors.Contains(this) || !References.Contains(slot))
                return Array.Empty<ReferenceLine>();
            if (slot == beforeStyle || slot == afterStyle)
                return owner.CollectReferences(slot == beforeStyle ? ReferenceKind.Before : ReferenceKind.After, _ => true);
            if (slot == partnerLine)
                return owner.CollectReferences(ReferenceKind.Partner, _ => true);

            var kind = slot == employeeLine ? ReferenceKind.Employee :
                BeforeSpeech ? ReferenceKind.After : ReferenceKind.Before;
            return owner.CollectReferences(kind, c => c.Id == cell.CharacterId);
        }

        public bool SelectReference(DialogueReference slot, ReferenceLine line)
        {
            if (line == null || !ReferenceOptions(slot).Contains(line)) return false;
            slot.Select(line);
            return true;
        }
    }
}

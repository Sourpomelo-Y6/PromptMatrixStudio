using PromptMatrixStudio.Common;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    public sealed class BatchReferenceOption
    {
        public string Label { get; }
        internal string Key { get; }
        internal string Fingerprint => shared != null ? BatchReferenceSettings.Hash(shared.Text) :
            adopted == null ? null : BatchReferenceSettings.Hash(adopted.Values.OrderBy(l => l.ActionId).ThenBy(l => l.ReactionId)
                .Select(l => new { l.ActionId, l.ReactionId, l.Text }));
        private readonly ReferenceLine shared;
        private readonly Dictionary<(string, string), ReferenceLine> adopted;

        internal BatchReferenceOption(string label, ReferenceLine sample = null, IEnumerable<ReferenceLine> lines = null)
        {
            Label = label;
            shared = sample;
            adopted = lines?.ToDictionary(l => (l.ActionId, l.ReactionId));
            if (sample != null)
                Key = BatchReferenceSettings.Hash(new { sample.PersonId, sample.InteractionId, sample.ActionId,
                    sample.ReactionId, sample.SourceKind, sample.SourceNumber });
            else if (adopted != null)
            {
                var first = adopted.Values.First();
                Key = BatchReferenceSettings.Hash(new { first.PersonId, first.InteractionId, first.AdoptedNumber });
            }
        }

        internal ReferenceLine Resolve(MatrixCell cell) =>
            shared ?? adopted?.GetValueOrDefault((cell.Action.Id, cell.Reaction.Id));
    }

    public sealed class BatchReferenceSlot : ObservableObject
    {
        public string Label { get; }
        internal DialogueReference Reference { get; }
        public List<BatchReferenceOption> Options { get; } = new() { new("使わない") };
        private BatchReferenceOption selected;
        public BatchReferenceOption Selected
        {
            get => selected;
            set
            {
                if (value == null || !Options.Contains(value) || selected == value) return;
                selected = value;
                OnPropertyChanged();
            }
        }

        internal BatchReferenceSlot(IDialogueReferences editor, DialogueReference slot)
        {
            Reference = slot;
            var lines = editor.ReferenceOptions(slot);
            Label = slot.Label + (slot.SharedSample ? "（共通）" : "（セル別）");
            if (slot.SharedSample)
                Options.AddRange(lines.Select(line => new BatchReferenceOption($"{line.Source}　{line.Text}", line)));
            else
                foreach (var group in lines.Where(l => l.AdoptedNumber > 0)
                    .GroupBy(l => (l.PersonId, l.InteractionId, l.AdoptedNumber)))
                    Options.Add(new BatchReferenceOption($"{group.First().AdoptedSource} ／ 採用 {group.Key.AdoptedNumber}案目", lines: group));
            if (Options.Count == 1) Options[0] = new("使わない（参考元なし）");
            selected = Options[0];
        }
    }

    public sealed record BatchPreviewRow(string Cell, int Missing, string Status, string Detail, bool Held);

    public sealed partial class BatchReferencePreview : ObservableObject
    {
        private readonly (MatrixCell cell, int missing)[] targets;
        public string Title { get; }
        public BatchReferenceSlot[] Slots { get; }
        public BatchPreviewRow[] Rows { get; private set; }
        public string Summary { get; private set; }
        private bool allowMissing;
        public bool AllowMissing
        {
            get => allowMissing;
            set { allowMissing = value; OnPropertyChanged(); Refresh(); }
        }

        internal BatchReferencePreview(string title, IDialogueReferences editor, IEnumerable<MatrixCell> cells,
            Func<MatrixCell, int> count)
        {
            if (editor is NarrationEditor narration)
            {
                BeforeSpeech = narration.BeforeSpeech;
                guidance = DialogueReference.NarrationGuidance;
                output = DialogueReference.NarrationOutput(narration.BeforeSpeech);
            }
            else
            {
                var speaker = editor is PartnerDialogueModel partner ? partner.Speaker : "従業員";
                guidance = DialogueReference.DialogueGuidance;
                output = $"生成するのは対象{speaker}のセリフのみです。";
            }
            Title = title;
            targets = cells.Select(c => (cell: c, missing: count(c))).Where(t => t.missing > 0).ToArray();
            Slots = editor.References.Select(slot => new BatchReferenceSlot(editor, slot)).ToArray();
            foreach (var slot in Slots) slot.PropertyChanged += (_, _) => Refresh();
            Refresh();
        }

        private void Refresh()
        {
            Prompts.Clear();
            var requested = Slots.Where(s => s.Selected != s.Options[0]).ToArray();
            int matched = 0;
            Rows = targets.Select(target =>
            {
                var details = new List<string>();
                bool missing = false;
                foreach (var slot in requested)
                {
                    var line = slot.Selected.Resolve(target.cell);
                    if (line == null)
                    {
                        missing = true;
                        details.Add($"{slot.Label}　{slot.Selected.Label} に対応する採用文がありません。");
                    }
                    else details.Add($"{slot.Label}　{line.Source}\n{line.Text}");
                }
                if (missing && AllowMissing) details.Add("このセルではすべての参考文を外します。");
                bool held = missing && !AllowMissing;
                bool use = requested.Length > 0 && !missing;
                if (use) matched++;
                if (!held)
                    Prompts.Add((target.cell.Action.Id, target.cell.Reaction.Id), !use ? "" :
                        DialogueReference.FormatPrompt(requested.Select(s => (s.Reference, s.Selected.Resolve(target.cell))),
                            guidance, output));
                return new BatchPreviewRow(target.cell.Label, target.missing,
                    held ? "保留" : use ? "参考あり" : "参考なし",
                    details.Count == 0 ? "参考文の指定なし" : string.Join("\n\n", details), held);
            }).ToArray();
            var active = Rows.Where(r => !r.Held).ToArray();
            Summary = $"不足 {Rows.Length}セル ／ 生成予定 {active.Length}セル・{active.Sum(r => r.Missing)}案"
                + $"（参考あり {matched}・参考なし {active.Length - matched}）／ 保留 {Rows.Length - active.Length}セル";
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(Rows));
            OnPropertyChanged(nameof(Summary));
        }
    }

    public partial class InteractionTextModel
    {
        public BatchReferencePreview[] PreviewBatchReferences(bool narration)
        {
            if (!CanEditEmployee || IsGenerating) return Array.Empty<BatchReferencePreview>();
            var prefix = $"{owner.SelectedCharacter.Name} ／ {owner.InteractionList.SelectedInteraction.Name} ／ ";
            Models.CellText Find(MatrixCell cell) => entries.GetValueOrDefault(
                Key(Current.CharacterId, Current.InteractionId, cell.Action.Id, cell.Reaction.Id));
            if (!narration)
            {
                var preview = new BatchReferencePreview(prefix + "従業員のセリフ", this, owner.Matrix.Cells,
                    cell => MissingDrafts(Find(cell)));
                preview.Restore(EmployeeSettingsPath());
                return new[] { preview };
            }
            return NarrationEditors.Where(e => NarrationMode != (e.BeforeSpeech ? "after" : "before"))
                .Select(e =>
                {
                    var preview = new BatchReferencePreview(prefix + (e.BeforeSpeech ? "地の文" : "描写文"),
                        e, owner.Matrix.Cells, cell => Missing(e.BeforeSpeech ? Find(cell)?.BeforeSpeech : Find(cell)?.AfterSpeech));
                    preview.Restore(EmployeeSettingsPath(e.BeforeSpeech ? "before" : "after"));
                    return preview;
                })
                .ToArray();
        }
    }

    public partial class PartnerDialogueModel
    {
        internal string Speaker => SelectedPartner.PartnerRole == Models.Character.PlayerRole ? "プレイヤー" : "お客";

        public BatchReferencePreview[] PreviewBatchReferences()
        {
            if (Current == null || generation != null) return Array.Empty<BatchReferencePreview>();
            var title = $"{SelectedPartner.Name} ／ {owner.InteractionList.SelectedInteraction.Name} ／ 相手のセリフ";
            var preview = new BatchReferencePreview(title, this, owner.Matrix.Cells, MissingForCell);
            var key = BatchReferenceSettings.Hash(new { Current.PartnerId, Current.InteractionId, SelectedPartner.PartnerRole });
            preview.Restore(StudioStorage.ResolveDataFile(Path.Combine(Path.GetDirectoryName(path),
                "partner-batch-references", key + ".json")));
            return new[] { preview };
        }
    }
}

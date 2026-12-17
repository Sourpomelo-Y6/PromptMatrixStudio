using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    // Previewing history must not create empty production cells or change the current selection.
    internal record ResponseSlots(int Free, IEnumerable<string> Existing, Action<string> Insert);

    public partial class InteractionTextModel
    {
        internal bool HistoryBusy => IsGenerating;

        internal ResponseSlots HistorySlots(ResponseRecord record, MatrixCell cell)
        {
            if (loadFailed) return null;
            entries.TryGetValue(Key(record.PersonId, record.InteractionId, record.ActionId, record.ReactionId), out var row);
            CellText Target() => GetOrCreateEntry(record.PersonId, record.InteractionId, cell);
            if (record.Kind == "従業員のセリフ")
            {
                var adopted = row?.Adoption;
                var existing = (row ?? new CellText()).TextDrafts.Select(d => d.EmployeeDialogue)
                    .Append(adopted?.Dialogue)
                    .Concat((adopted?.AdditionalText ?? Array.Empty<SceneTextDraft>()).Select(d => d.EmployeeDialogue));
                return new ResponseSlots(MissingDrafts(row), existing, text =>
                {
                    var drafts = Target().TextDrafts;
                    var blank = drafts.FirstOrDefault(d => !d.HasEmployeeDialogue);
                    if (blank == null) drafts.Add(new SceneTextDraft { EmployeeDialogue = text });
                    else drafts[drafts.IndexOf(blank)] = blank.WithEmployeeDialogue(text);
                    NotifyGenerationScope();
                });
            }

            NarrationSet Set(CellText entry) => record.Kind == "地の文" ? entry.BeforeSpeech : entry.AfterSpeech;
            var set = row == null ? new NarrationSet() : Set(row);
            return new ResponseSlots(set.Drafts.Count(d => string.IsNullOrWhiteSpace(d.Text)),
                set.Drafts.Select(d => d.Text).Concat(set.Adopted), text =>
                {
                    Set(Target()).Drafts.First(d => string.IsNullOrWhiteSpace(d.Text)).Text = text;
                    OnPropertyChanged(nameof(NarrationScope));
                });
        }
    }

    public partial class PartnerDialogueModel
    {
        internal bool HistoryBusy => generation != null;

        internal ResponseSlots HistorySlots(ResponseRecord record, MatrixCell cell)
        {
            if (loadFailed) return null;
            entries.TryGetValue((record.PersonId, record.InteractionId, record.ActionId, record.ReactionId), out var row);
            return new ResponseSlots(row?.Drafts.Count(d => string.IsNullOrWhiteSpace(d.Text)) ?? 3,
                row == null ? Array.Empty<string>() : ExistingLines(row), text =>
                {
                    var target = GetEntry(record.PersonId, record.InteractionId, cell);
                    target.Drafts.First(d => string.IsNullOrWhiteSpace(d.Text)).Text = text;
                    OnPropertyChanged(nameof(BatchScope));
                });
        }
    }

    public sealed partial class ResponseHistoryModel
    {
        private readonly MainWindowModel owner;
        private string editedText = "";
        private string importMessage = "";
        public string EditedText
        {
            get => editedText;
            set { editedText = value; OnPropertyChanged(); ImportMessage = ""; }
        }

        public string ImportMessage
        {
            get => importMessage;
            private set { importMessage = value; OnPropertyChanged(); }
        }

        private record Destination(Character Person, InteractionType Interaction, MatrixCell Cell, ResponseSlots Slots);
        private Destination Resolve(out string description)
        {
            var record = Selected;
            description = "履歴を選択してください。";
            if (record == null || !records.Contains(record)) return null;
            var role = record.Kind switch
            {
                "従業員のセリフ" or "地の文" or "描写文" => Character.EmployeeType,
                "お客のセリフ" => Character.CustomerRole,
                "プレイヤーのセリフ" => Character.PlayerRole,
                _ => null
            };
            description = "元の人物または交流を特定できません。";
            if (string.IsNullOrWhiteSpace(record.PersonId) || string.IsNullOrWhiteSpace(record.InteractionId)) return null;
            var people = owner.Characters.Where(c => c.Id == record.PersonId).ToArray();
            var interactions = owner.InteractionList.Interactions.Where(i => i.Id == record.InteractionId).ToArray();
            if (people.Length != 1 || interactions.Length != 1) return null;
            var person = people[0];
            var interaction = interactions[0];
            description = "人物の役割または文章の種類が依頼時と一致しません。";
            if (role == null || person.StudioRole != role || !person.HasValidRole()) return null;
            var cells = MatrixModel.EnabledCells(interaction)
                .Where(c => c.Action.Id == record.ActionId && c.Reaction.Id == record.ReactionId).ToArray();
            description = "行動が無効か、元の行動・反応を特定できません。";
            if (cells.Length != 1) return null;
            var cell = cells[0];
            var slots = role == Character.EmployeeType
                ? owner.InteractionText.HistorySlots(record, cell)
                : owner.PartnerDialogue.HistorySlots(record, cell);
            description = "候補データを読み込めないため操作できません。";
            if (slots == null) return null;
            description = $"{person.Name} / {interaction.Name} / {cell.Label} / {record.DisplayKind}　空き {slots.Free} 枠";
            return new Destination(person, interaction, cell, slots);
        }

        public string DestinationLabel
        {
            get { Resolve(out var description); return description; }
        }

        public void RefreshDestination() => OnPropertyChanged(nameof(DestinationLabel));

        public void UseSelection(string text)
        {
            if (Selected == null || string.IsNullOrWhiteSpace(text))
            {
                ImportMessage = "原文から取り込む部分を選択してください。";
                return;
            }
            EditedText = text;
        }

        private Destination CheckDestination()
        {
            RefreshDestination();
            var target = Resolve(out var description);
            if (target == null) ImportMessage = description;
            else if (owner.InteractionText.HistoryBusy || owner.PartnerDialogue.HistoryBusy)
            {
                ImportMessage = "文章生成が終了してから操作してください。";
                return null;
            }
            return target;
        }

        public bool AddCandidate()
        {
            var target = CheckDestination();
            if (target == null) return false;
            var text = EditedText?.Trim();
            if (string.IsNullOrEmpty(text)) ImportMessage = "本文を入力してください。";
            else if (target.Slots.Existing.Any(line => line?.Trim() == text))
                ImportMessage = "候補または採用済みの文章と重複しています。";
            else if (target.Slots.Free <= 0) ImportMessage = "候補が3枠とも埋まっています。";
            else
            {
                target.Slots.Insert(text);
                RefreshDestination();
                ImportMessage = "候補に追加しました。「元のセルへ」で確認して保存してください。";
                return true;
            }
            return false;
        }

        public bool OpenSource()
        {
            var target = CheckDestination();
            if (target == null) return false;
            if (target.Person.StudioRole == Character.EmployeeType)
                owner.SelectedCharacter = target.Person;
            else owner.PartnerDialogue.SelectedPartner = target.Person;
            owner.InteractionList.SelectedInteraction = target.Interaction;
            owner.Matrix.SelectedCell = owner.Matrix.Cells.First(c =>
                c.Action == target.Cell.Action && c.Reaction == target.Cell.Reaction);
            ImportMessage = "";
            return true;
        }
    }
}

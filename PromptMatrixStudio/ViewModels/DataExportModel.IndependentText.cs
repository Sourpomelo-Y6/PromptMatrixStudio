using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixStudio.ViewModels
{
    public partial class InteractionTextModel
    {
        internal IEnumerable<CellText> ExportTextRows => !loadFailed ? entries.Values
            : throw new InvalidDataException("文章データの読み込みエラーを解消してください。");
    }

    public partial class PartnerDialogueModel
    {
        internal IEnumerable<PartnerDialogue> ExportPartnerRows => !loadFailed ? entries.Values
            : throw new InvalidDataException("相手のセリフの読み込みエラーを解消してください。");
    }

    public partial class DataExportModel
    {
        private bool useIndependentText;
        public bool UseIndependentText
        {
            get => useIndependentText;
            set
            {
                if (useIndependentText == value) return;
                useIndependentText = value;
                if (!value) { UseRuleVersion2 = false; UseRuleVersion3 = false; }
                OnPropertyChanged();
                InteractionInspection = InspectInteractionPrompt;
                SetCompleteInspection(true, "全従業員・全交流の有効セルを検査します。", Array.Empty<ExportCellIssue>());
            }
        }

        private bool useRuleVersion2;
        public bool UseRuleVersion2
        {
            get => useRuleVersion2;
            set
            {
                var enabled = UseIndependentText && value;
                if (useRuleVersion2 == enabled) return;
                useRuleVersion2 = enabled;
                if (enabled) UseRuleVersion3 = false;
                OnPropertyChanged();
                InteractionInspection = InspectInteractionPrompt;
                SetCompleteInspection(true, "ルール版が変更されました。全件を再検査してください。", Array.Empty<ExportCellIssue>());
            }
        }

        private string AddIndependentText(GamePackage package, IReadOnlyList<Character> selected, bool all)
        {
            var people = owner.Characters.ToDictionary(c => c.Id);
            foreach (var person in package.Characters)
            {
                var source = people[person.Id];
                if (!source.HasValidRole())
                    throw new InvalidDataException(person.Name + "：キャラクターの種類と役割を確認してください。");
                person.PartnerRole = source.PartnerRole;
            }
            // Old dual-role records cannot be assigned to either speaker automatically.
            var excluded = package.Characters.RemoveAll(c => c.CharacterType == Character.CustomerOrPlayerType && c.PartnerRole == null);
            var partners = package.Characters.Where(c => c.PartnerRole != null).Select(c => c.Id).ToHashSet();
            var employees = selected.Select(c => c.Id).ToHashSet();
            if (!all) package.Characters.RemoveAll(c => c.CharacterType == Character.EmployeeType && !employees.Contains(c.Id));
            var cells = (from interaction in package.Interactions
                         from action in interaction.Actions
                         from reaction in interaction.Reactions
                         select (interaction.Id, action.Id, reaction.Id)).ToHashSet();
            package.PartnerDialogues = new List<PackageLines>();
            package.Narrations = new List<PackageNarration>();

            static List<Dictionary<string, string>> Japanese(IEnumerable<string> lines) =>
                lines.Select(line => new Dictionary<string, string> { ["ja"] = line }).ToList();

            foreach (var row in owner.PartnerDialogue.ExportPartnerRows)
            {
                if (row.Adopted.Length == 0 || !cells.Contains((row.InteractionId, row.ActionId, row.ReactionId))) continue;
                if (!partners.Contains(row.PartnerId))
                    throw new InvalidDataException($"採用済みの相手のセリフに未登録または役割不一致の人物があります。人物ID {row.PartnerId}");
                package.PartnerDialogues.Add(new PackageLines
                {
                    CharacterId = row.PartnerId, InteractionId = row.InteractionId,
                    ActionId = row.ActionId, ReactionId = row.ReactionId, Lines = Japanese(row.Adopted)
                });
            }

            foreach (var row in owner.InteractionText.ExportTextRows)
            {
                if (!cells.Contains((row.InteractionId, row.ActionId, row.ReactionId))
                    || (!all && !employees.Contains(row.CharacterId))) continue;
                if (!employees.Contains(row.CharacterId) && (row.Adoption != null ||
                    row.BeforeSpeech.Adopted.Length > 0 || row.AfterSpeech.Adopted.Length > 0))
                    throw new InvalidDataException($"採用済みの従業員素材に未登録または役割不一致の人物があります。人物ID {row.CharacterId}");
                void AddNarration(string position, string[] lines)
                {
                    if (lines.Length == 0) return;
                    package.Narrations.Add(new PackageNarration
                    {
                        CharacterId = row.CharacterId, InteractionId = row.InteractionId,
                        ActionId = row.ActionId, ReactionId = row.ReactionId, Position = position, Lines = Japanese(lines)
                    });
                }
                AddNarration("before", row.BeforeSpeech.Adopted);
                AddNarration("after", row.AfterSpeech.Adopted);
            }
            var before = package.Narrations.Count(n => n.Position == "before");
            var after = package.Narrations.Count - before;
            var count = (long)employees.Count * cells.Count;
            return $"任意素材の未採用　相手のセリフ {(long)partners.Count * cells.Count - package.PartnerDialogues.Count} 件"
                + $"・発言前の描写 {count - before} 件・発言後の描写 {count - after} 件"
                + (excluded > 0 ? $"。役割未設定の人物 {excluded} 人を除外しました。" : "")
                + (partners.Count == 0 ? " 通常交流にはお客またはプレイヤーが1人以上必要です。" : "");
        }
    }
}

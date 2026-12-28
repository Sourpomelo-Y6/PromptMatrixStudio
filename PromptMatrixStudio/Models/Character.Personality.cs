using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Windows.Input;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

namespace PromptMatrixStudio.Models
{
    public partial class Character
    {
        private static readonly Dictionary<string, (string Name, string Style, string Skill)> presets = new()
        {
            ["standard"] = ("標準","standard","none"), ["bright"] = ("明るい","early","start"),
            ["quiet"] = ("おとなしい","late","focus"), ["diligent"] = ("真面目","standard","backup"),
            ["friendly"] = ("甘え上手","standard","welcome"), ["cool"] = ("クール","standard","comfort"),
            ["whimsical"] = ("気まぐれ","early","focus")
        };
        [JsonIgnore] public Dictionary<string,string> Personalities { get; } =
            System.Linq.Enumerable.ToDictionary(presets, x => x.Key, x => x.Value.Name);
        [JsonIgnore] public Dictionary<string,string> Styles { get; } = new()
            { ["standard"]="標準", ["early"]="積極型", ["late"]="慎重型" };
        [JsonIgnore] public Dictionary<string,string> Skills { get; } = new()
        {
            ["none"]="なし", ["start"]="好スタート", ["focus"]="後半の集中",
            ["welcome"]="はじめまして", ["comfort"]="いつもの安心感", ["backup"]="助っ人上手"
        };
        private string personality = "standard", style = "standard", skill = "none", note = "";
        private (string Personality,string Style,string Skill,string Note) saved = ("standard","standard","none","");
        public string PersonalityId { get => personality; set { personality=value; Changed(nameof(PersonalityId)); } }
        public string ReactionStyleId { get => style; set { style=value; Changed(nameof(ReactionStyleId)); } }
        public string SkillId { get => skill; set { skill=value; Changed(nameof(SkillId)); } }
        public string PersonalityNote { get => note; set { note=value ?? ""; Changed(nameof(PersonalityNote)); } }
        internal string PersonalityError => CharacterType == EmployeeType
            ? PersonalityContract.Error(true, personality, style, skill) : null;
        internal bool HasPersonality => CharacterType == EmployeeType &&
            (personality != "standard" || style != "standard" || skill != "none");
        internal string PersonalityPrompt => CharacterType != EmployeeType ? "" :
            (personality != "standard" && presets.TryGetValue(personality ?? "", out var item) ? "\n性格：" + item.Name : "")
            + (string.IsNullOrWhiteSpace(note) ? "" : "\n性格の補足：" + note.Trim());

        [JsonIgnore] public string Recommendation => presets.TryGetValue(personality ?? "",out var item)
            ? $"おすすめ　{Styles[item.Style]} ＋ {Skills[item.Skill]}" : "性格を選び直してください。";
        [JsonIgnore] public string PersonalityStatus => PersonalityError ??
            (saved == (personality,style,skill,note) ? "" : "未保存　キャラクター一覧の「保存」で確定します。");
        [JsonIgnore] public string SkillDetail => skill switch
        {
            "start" => "1手目に好意的な反応が出やすくなります。",
            "focus" => "6手目が行動のとき、好意的な反応が出やすくなります。",
            "welcome" => "来店3回目までの2回目の行動で発動します。",
            "comfort" => "常連客が初めて戸惑い・拒否を示した後、次の行動で発動します。",
            "backup" => "指名された人の代わりに担当すると初手で発動します。",
            _ => ""
        };
        [JsonIgnore] public ICommand ApplyRecommendation { get; }
        [JsonIgnore] public ICommand RestorePersonality { get; }
        public Character()
        {
            ApplyRecommendation = new RelayCommand(() =>
            {
                if (!presets.TryGetValue(personality ?? "",out var item)) return;
                ReactionStyleId = item.Style;
                SkillId = item.Skill;
            });
            RestorePersonality = new RelayCommand(() =>
                (PersonalityId, ReactionStyleId, SkillId, PersonalityNote) = saved);
        }
        internal void AcceptPersonality()
        {
            saved = (personality,style,skill,note);
            OnPropertyChanged(nameof(PersonalityStatus));
        }
        private void Changed(string field)
        {
            OnPropertyChanged(field);
            OnPropertyChanged(nameof(Recommendation));
            OnPropertyChanged(nameof(SkillDetail));
            OnPropertyChanged(nameof(PersonalityStatus));
        }
    }
}

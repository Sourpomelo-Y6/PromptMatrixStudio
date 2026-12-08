using PromptMatrixStudio.Common;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PromptMatrixStudio.Models
{
    public class InteractionType : ObservableObject
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        private string name = "新しい交流";
        private string description = "";
        public string Name { get => name; set { name = value; OnPropertyChanged(); } }
        public string Description { get => description; set { description = value; OnPropertyChanged(); } }
        public List<InteractionReaction> Reactions { get; set; } = InteractionReaction.CreateDefaults();
        public List<InteractionAction> Actions { get; set; } = InteractionAction.CreateDefaults();
    }

    public class InteractionAction : ObservableObject
    {
        public static readonly string[] Ids = { "start", "move_directly", "match_partner", "move_intensely", "feint_stop", "capture_heart", "open_heart", "capture_and_open" };
        private static readonly string[] Labels = { "行動開始（切り替え）", "素直に動かす", "相手に合わせる", "激しく動かす", "フェイント・急にやめる", "心をつかむ", "心を開く", "同時発動（心をつかむ・心を開く）" };
        private string prompt = "";
        public string Prompt { get => prompt; set { prompt = value; OnPropertyChanged(); } }
        public string Id { get; set; }
        [JsonIgnore]
        public string Label => Array.IndexOf(Ids, Id) is int index && index >= 0 ? Labels[index] : Id;
        private bool enabled = true;
        public bool Enabled { get => enabled; set { enabled = value; OnPropertyChanged(); } }
        public static List<InteractionAction> CreateDefaults()
        {
            var actions = new List<InteractionAction>();
            foreach (var id in Ids) actions.Add(new InteractionAction { Id = id });
            return actions;
        }
    }
}

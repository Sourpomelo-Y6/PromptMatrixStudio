using PromptMatrixStudio.Common;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PromptMatrixStudio.Models
{
    public class InteractionReaction : ObservableObject
    {
        public static readonly string[] Ids = { "normal", "favorable", "eager", "refuse", "confused", "down" };
        private static readonly string[] Labels = { "通常", "好意的", "熱心", "拒否", "戸惑い", "ダウン" };
        public string Id { get; set; }
        [JsonIgnore]
        public string Label => System.Array.IndexOf(Ids, Id) is int index && index >= 0 ? Labels[index] : Id;
        private string prompt = "";
        public string Prompt { get => prompt; set { prompt = value; OnPropertyChanged(); } }
        public static List<InteractionReaction> CreateDefaults()
        {
            var reactions = new List<InteractionReaction>();
            foreach (var id in Ids) reactions.Add(new InteractionReaction { Id = id });
            return reactions;
        }
    }
}

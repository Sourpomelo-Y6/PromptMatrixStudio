using System;
using System.Text.Json.Serialization;

namespace PromptMatrixStudio.Models
{
    public class SceneTextDraft
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string ImagePrompt { get; set; }
        public string CustomerDialogue { get; set; }
        public string PlayerDialogue { get; set; }
        public string PreDialogueNarration { get; set; }
        public string EmployeeDialogue { get; set; }
        public string Narration { get; set; }

        [JsonIgnore]
        public bool HasEmployeeDialogue => !string.IsNullOrWhiteSpace(EmployeeDialogue);

        public SceneTextDraft WithNarration(string narration)
        {
            var copy = (SceneTextDraft)MemberwiseClone();
            copy.Narration = narration;
            return copy;
        }

        public SceneTextDraft WithEmployeeDialogue(string dialogue)
        {
            var copy = (SceneTextDraft)MemberwiseClone();
            copy.EmployeeDialogue = dialogue;
            return copy;
        }

        [JsonIgnore]
        public bool IsComplete => Array.TrueForAll(
            new[] { CustomerDialogue, PlayerDialogue, PreDialogueNarration, EmployeeDialogue, Narration },
            value => !string.IsNullOrWhiteSpace(value));
    }
}

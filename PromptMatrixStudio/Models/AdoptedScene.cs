using System;

namespace PromptMatrixStudio.Models
{
    public class AdoptedScene
    {
        public SceneTextDraft[] AdditionalText { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public int TextCount => 1 + (AdditionalText?.Length ?? 0);
        public string CandidateId { get; set; }
        public string Dialogue { get; set; }
        public string Narration { get; set; }
        public string CustomerDialogue { get; set; }
        public string PlayerDialogue { get; set; }
        public string PreDialogueNarration { get; set; }
        public DateTimeOffset AdoptedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}

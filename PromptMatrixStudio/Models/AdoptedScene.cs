using System;

namespace PromptMatrixStudio.Models
{
    public class AdoptedScene
    {
        public string CandidateId { get; set; }
        public string Dialogue { get; set; }
        public string Narration { get; set; }
        public string CustomerDialogue { get; set; }
        public string PlayerDialogue { get; set; }
        public string PreDialogueNarration { get; set; }
        public DateTimeOffset AdoptedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}

using System;
using System.Text.Json.Serialization;

namespace PromptMatrixStudio.Models
{
    public class AdoptedScene
    {
        public SceneTextDraft[] AdditionalText { get; set; }
        // Unmarked legacy records must still contain a valid pair.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Partial { get; set; }
        [JsonIgnore]
        public bool HasImage => !string.IsNullOrWhiteSpace(CandidateId);
        [JsonIgnore]
        public bool HasDialogue => !string.IsNullOrWhiteSpace(Dialogue);
        [JsonIgnore]
        public bool Complete => HasImage && HasDialogue;
        [JsonIgnore]
        public int TextCount => HasDialogue ? 1 + (AdditionalText?.Length ?? 0) : 0;

        internal bool IsValid()
        {
            if (CandidateId != null && !Guid.TryParseExact(CandidateId, "N", out _)) return false;
            if (Dialogue != null && !HasDialogue) return false;
            if (!HasDialogue && (AdditionalText != null || Narration != null || CustomerDialogue != null
                || PlayerDialogue != null || PreDialogueNarration != null)) return false;
            return Partial ? HasImage != HasDialogue : Complete;
        }

        internal AdoptedScene WithImage(string id)
        {
            if (id == null && !HasDialogue) return null;
            var next = (AdoptedScene)MemberwiseClone();
            next.CandidateId = id;
            next.Partial = !next.Complete;
            next.AdoptedAt = DateTimeOffset.UtcNow;
            return next;
        }

        public string CandidateId { get; set; }
        public string Dialogue { get; set; }
        public string Narration { get; set; }
        public string CustomerDialogue { get; set; }
        public string PlayerDialogue { get; set; }
        public string PreDialogueNarration { get; set; }
        public DateTimeOffset AdoptedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}

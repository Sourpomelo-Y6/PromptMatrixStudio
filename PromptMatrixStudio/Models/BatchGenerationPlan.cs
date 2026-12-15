using System;
using System.Collections.Generic;

namespace PromptMatrixStudio.Models
{
    public class BatchGenerationPlan
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public string CharacterId { get; set; }
        public string CharacterName { get; set; }
        public string InteractionId { get; set; }
        public string InteractionName { get; set; }
        public ulong Seed { get; set; }
        public bool RegenerateAll { get; set; }
        public int SkippedGeneratedCount { get; set; }
        public int SkippedPendingCount { get; set; }
        public string State { get; set; } = "Ready";
        public List<GenerationCandidate> Items { get; set; } = new List<GenerationCandidate>();
    }
}

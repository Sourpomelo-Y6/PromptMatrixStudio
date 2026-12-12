using System;

namespace PromptMatrixStudio.Models
{
    public class GenerationCandidate
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string CharacterId { get; set; }
        public string CharacterName { get; set; }
        public string InteractionId { get; set; }
        public string InteractionName { get; set; }
        public string ActionId { get; set; }
        public string ReactionId { get; set; }
        public string CellLabel { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public string SourceTextDraftId { get; set; }
        public string SourceImagePrompt { get; set; }
        public string SourceEmployeeDialogue { get; set; }
        public string Positive { get; set; }
        public string Negative { get; set; }
        public ulong Seed { get; set; }
        public string ServerUrl { get; set; }
        public string WorkflowJson { get; set; }
        public CellPromptSettings PromptSettings { get; set; }
        public string[] FeatureIds { get; set; }
        public string PromptId { get; set; }
        public string Status { get; set; } = "Prepared";
        public string Error { get; set; }
        public string ImageFile { get; set; }
        public string OutputNodeId { get; set; }
        public string SourceFilename { get; set; }
        public string SourceSubfolder { get; set; }
        public string SourceType { get; set; }
    }
}

using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PromptMatrixStudio.Services
{
    public class BatchPlanStorage
    {
        private readonly string path;
        public BatchPlanStorage(string path) { this.path = StudioStorage.ResolveDataFile(path); }

        public FileStream AcquireLock()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }

        public BatchGenerationPlan Load()
        {
            if (!File.Exists(path)) return null;
            var plan = JsonSerializer.Deserialize<BatchGenerationPlan>(File.ReadAllText(path))
                ?? throw new InvalidDataException("一括生成の計画が空です。");
            Validate(plan);
            return plan;
        }

        public void Save(BatchGenerationPlan plan)
        {
            Validate(plan);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(plan, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(path + ".tmp", path, true);
        }

        private static void Validate(BatchGenerationPlan plan)
        {
            if (!Guid.TryParseExact(plan.Id, "N", out _) || string.IsNullOrWhiteSpace(plan.CharacterId)
                || string.IsNullOrWhiteSpace(plan.InteractionId) || plan.Items == null
                || !new[] { "Ready", "Running", "Paused", "Completed", "Closed" }.Contains(plan.State)
                || plan.SkippedGeneratedCount < 0 || plan.SkippedPendingCount < 0)
                throw new InvalidDataException("一括生成の計画が不正です。");
            if (plan.Items.Any(item => item == null || !Guid.TryParseExact(item.Id, "N", out _)
                || item.CharacterId != plan.CharacterId || item.InteractionId != plan.InteractionId || item.Seed != plan.Seed
                || !InteractionAction.Ids.Contains(item.ActionId) || !InteractionReaction.Ids.Contains(item.ReactionId)
                || string.IsNullOrWhiteSpace(item.WorkflowJson)
                || !new[] { "Prepared", "Sending", "Pending", "Completed", "Failed", "Unknown" }.Contains(item.Status))
                || plan.Items.Select(item => item.Id).Distinct().Count() != plan.Items.Count
                || plan.Items.Select(item => item.ActionId + "/" + item.ReactionId).Distinct().Count() != plan.Items.Count)
                throw new InvalidDataException("一括生成の対象セル・seed・進捗が不正です。");
        }
    }
}

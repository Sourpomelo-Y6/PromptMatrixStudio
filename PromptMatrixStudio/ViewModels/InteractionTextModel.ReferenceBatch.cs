using PromptMatrixStudio.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace PromptMatrixStudio.ViewModels
{
    internal sealed record ReferenceChoice(string Key, string Fingerprint);

    internal sealed record BatchReferenceSettings(bool AllowMissing, ReferenceChoice[] Choices)
    {
        internal static string Hash(object value) =>
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    }

    public sealed partial class BatchReferencePreview
    {
        private readonly string guidance;
        private readonly string output;
        internal bool? BeforeSpeech { get; }
        internal bool Ready => !loadFailed && (!NeedsConfirmation || Confirmed);
        internal static bool CanRun(BatchReferencePreview[] previews) =>
            previews.All(p => p != null && p.Ready) && previews.Any(p => p.CanStart);
        internal static bool Validate(BatchReferencePreview[] previews, BatchReferencePreview[] current) =>
            previews != null && previews.Length == current.Length && CanRun(previews)
                && previews.Zip(current, (p, c) => p.Matches(c)).All(match => match);
        internal static string HeldSummary(BatchReferencePreview[] previews) =>
            string.Join("　", previews.Select(p => (p.BeforeSpeech switch
            {
                true => "地の文", false => "描写文", null => ""
            }) + $"保留 {p.Rows.Count(r => r.Held)} セル"));
        private bool loadFailed;
        private bool confirmed;
        internal string SettingsPath { get; private set; }
        internal Dictionary<(string action, string reaction), string> Prompts { get; } = new();
        public string Warning { get; private set; }
        public bool NeedsConfirmation => !loadFailed && !string.IsNullOrEmpty(Warning);
        public bool Confirmed
        {
            get => confirmed;
            set { confirmed = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanStart)); }
        }
        public bool CanStart => Prompts.Count > 0 && Ready;

        private BatchReferenceSettings Capture() => new(AllowMissing, Slots.Select(slot =>
            new ReferenceChoice(slot.Selected.Key, slot.Selected.Fingerprint)).ToArray());

        private bool Apply(BatchReferenceSettings settings)
        {
            if (settings?.Choices == null || settings.Choices.Length != Slots.Length ||
                settings.Choices.Any(c => c == null || (c.Key == null) != (c.Fingerprint == null)))
                throw new InvalidDataException("項目が不正です。");
            var changes = new List<string>();
            AllowMissing = settings.AllowMissing;
            for (int i = 0; i < Slots.Length; i++)
            {
                var slot = Slots[i];
                var choice = settings.Choices[i];
                var match = slot.Options.FirstOrDefault(o => o.Key == choice.Key);
                slot.Selected = match ?? slot.Options[0];
                if (match == null) changes.Add(slot.Label + "の参考元が見つからず解除しました。");
                else if (match.Fingerprint != choice.Fingerprint) changes.Add(slot.Label + "の参考文が変わりました。");
            }
            Warning = string.Join(" ", changes);
            return changes.Count == 0;
        }

        internal void Restore(string path)
        {
            SettingsPath = path;
            if (!File.Exists(path)) return;
            try
            {
                Apply(JsonSerializer.Deserialize<BatchReferenceSettings>(File.ReadAllText(path)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                loadFailed = true;
                Warning = "参考文設定を読み込めません。保存データを確認してください。" + ex.Message;
            }
        }

        internal bool Matches(BatchReferencePreview current) =>
            Ready && SettingsPath == current.SettingsPath && !current.loadFailed && current.Apply(Capture())
            && targets.Select(t => (t.cell.Action.Id, t.cell.Reaction.Id, t.missing))
                .SequenceEqual(current.targets.Select(t => (t.cell.Action.Id, t.cell.Reaction.Id, t.missing)))
            && Rows.SequenceEqual(current.Rows);

        internal void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            var temp = StudioStorage.ResolveDataFile(SettingsPath + ".tmp");
            File.WriteAllText(temp, JsonSerializer.Serialize(Capture()));
            File.Move(temp, SettingsPath, true);
        }
    }

    public partial class PartnerDialogueModel
    {
        internal event Action ReviewPartnerBatch;

        public Task GenerateReferenceBatchAsync(BatchReferencePreview preview)
        {
            if (!GenerateBatch.CanExecute(null)) return Task.CompletedTask;
            if (preview == null || !preview.CanStart || !preview.Matches(PreviewBatchReferences().Single()))
            {
                Message = "対象または参考文を再確認してください。生成は開始していません。";
                return Task.CompletedTask;
            }
            return RunGenerationAsync(true, preview);
        }
    }

    public partial class InteractionTextModel
    {
        internal event Action ReviewEmployeeBatch;
        internal event Action ReviewNarrationBatch;

        public Task GenerateNarrationReferenceBatchAsync(BatchReferencePreview[] previews)
        {
            if (!GenerateNarrationBatch.CanExecute(null)) return Task.CompletedTask;
            if (!BatchReferencePreview.Validate(previews, PreviewBatchReferences(true)))
            {
                NarrationStatus = "対象または参考文を再確認してください。生成は開始していません。";
                return Task.CompletedTask;
            }
            return RunNarrationAsync(null, previews);
        }

        private string EmployeeSettingsPath(string kind = "employee")
        {
            var key = BatchReferenceSettings.Hash(new { Current.CharacterId, Current.InteractionId });
            return StudioStorage.ResolveDataFile(Path.Combine(Path.GetDirectoryName(storagePath),
                kind + "-batch-references", key + ".json"));
        }

        public Task GenerateReferenceBatchAsync(BatchReferencePreview preview)
        {
            if (preview == null || !GenerateBatch.CanExecute(null)) return Task.CompletedTask;
            if (!preview.CanStart || !preview.Matches(PreviewBatchReferences(false).Single()))
            {
                GenerationMessage = "対象または参考文を再確認してください。生成は開始していません。";
                return Task.CompletedTask;
            }
            return GenerateAsync(true, preview);
        }
    }
}

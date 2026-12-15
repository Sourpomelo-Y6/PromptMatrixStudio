using PromptMatrixStudio.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PromptMatrixStudio.ViewModels
{
    public enum TextBatchMode { Missing, Regenerate, Resume }

    public sealed partial class BatchReferencePreview
    {
        private sealed record OriginalCell(string Action, string Reaction, string Label, string[] Lines);
        private sealed record Backup(string Title, string Scope, OriginalCell[] Cells);
        private readonly Dictionary<(string, string), string[]> original = new();
        private readonly Dictionary<(string, string), string[]> previous = new();
        private string backupError;
        private string lastBackup;
        private TextBatchMode mode;
        private string BackupDirectory => Path.ChangeExtension(SettingsPath, "backups");
        public TextBatchMode Mode
        {
            get => mode;
            set
            {
                if (value == mode || !Enum.IsDefined(typeof(TextBatchMode), value)) return;
                mode = value;
                Refresh();
            }
        }
        public bool Replacing => Mode != TextBatchMode.Missing;
        public int ReplacementCount { get; private set; }
        public string ResumeError => Mode == TextBatchMode.Resume ? backupError : null;

        private void LoadPrevious()
        {
            try
            {
                var directory = StudioStorage.ResolveDataFile(BackupDirectory);
                if (!Directory.Exists(directory)) return;
                lastBackup = Directory.EnumerateFiles(directory, "*.json")
                    .OrderByDescending(p => p, StringComparer.Ordinal).FirstOrDefault();
                if (lastBackup == null) return;
                var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(StudioStorage.ResolveDataFile(lastBackup)));
                if (backup?.Scope != Path.GetFileName(SettingsPath) || backup.Cells == null)
                    throw new InvalidDataException("再生成の対象が一致しません。");
                foreach (var cell in backup.Cells)
                    if (cell?.Lines?.Length != 3 || cell.Action == null || cell.Reaction == null ||
                        !previous.TryAdd((cell.Action, cell.Reaction), cell.Lines))
                        throw new InvalidDataException("再生成の候補データが不正です。");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                previous.Clear();
                backupError = "前回の再生成を読み込めません。" + ex.Message;
            }
        }

        private void SaveOriginals()
        {
            var cells = targets.Where(t => Prompts.ContainsKey((t.Action.Id, t.Reaction.Id)))
                .Select(t => new OriginalCell(t.Action.Id, t.Reaction.Id, t.Label,
                    original[(t.Action.Id, t.Reaction.Id)])).ToArray();
            var backup = new Backup(Title, Path.GetFileName(SettingsPath), cells);
            var file = StudioStorage.ResolveDataFile(Path.Combine(BackupDirectory,
                $"{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.json"));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var temp = StudioStorage.ResolveDataFile(file + ".tmp");
            File.WriteAllText(temp, JsonSerializer.Serialize(backup, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }));
            File.Move(temp, file);
        }

        // Each successful replacement differs from the old text. Later manual edits
        // also count as changes and must not be overwritten when resuming.
        internal int[] Positions(string action, string reaction)
        {
            var key = (action, reaction);
            var lines = original[key];
            return Enumerable.Range(0, 3).Where(i => Mode switch
            {
                TextBatchMode.Missing => string.IsNullOrWhiteSpace(lines[i]),
                TextBatchMode.Resume => previous.TryGetValue(key, out var old) && old[i] == lines[i],
                _ => true
            }).ToArray();
        }

        internal bool Unchanged(string action, string reaction, int index, string text) =>
            original[(action, reaction)][index] == (text ?? "");

        private bool SameInputs(BatchReferencePreview current)
        {
            current.Mode = Mode;
            return (!Replacing || lastBackup == current.lastBackup)
                && original.Count == current.original.Count && original.All(pair =>
                    current.original.TryGetValue(pair.Key, out var lines) && pair.Value.SequenceEqual(lines));
        }
    }
}

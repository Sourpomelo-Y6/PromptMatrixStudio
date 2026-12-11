using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace PromptMatrixStudio.Services
{
    public class CandidateStorage
    {
        private readonly string directory;
        public CandidateStorage(string directory)
        {
            this.directory = StudioStorage.ResolveDataFile(directory);
        }

        private string Folder(GenerationCandidate candidate)
        {
            if (!Guid.TryParseExact(candidate.Id, "N", out _))
                throw new InvalidDataException("生成候補のIDが不正です。");
            return StudioStorage.ResolveDataFile(Path.Combine(directory, candidate.Id));
        }

        public string ImagePath(GenerationCandidate candidate)
        {
            if (candidate.ImageFile != "image.png") throw new InvalidDataException("候補画像のパスが不正です。");
            return StudioStorage.ResolveDataFile(Path.Combine(Folder(candidate), "image.png"));
        }

        public void Save(GenerationCandidate candidate)
        {
            var folder = Folder(candidate);
            Directory.CreateDirectory(folder);
            var path = StudioStorage.ResolveDataFile(Path.Combine(folder, "candidate.json"));
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(candidate, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(path + ".tmp", path, true);
        }

        public void SaveImage(GenerationCandidate candidate, byte[] png)
        {
            var folder = Folder(candidate);
            Directory.CreateDirectory(folder);
            var path = StudioStorage.ResolveDataFile(Path.Combine(folder, "image.png"));
            File.WriteAllBytes(path + ".tmp", png);
            File.Move(path + ".tmp", path, true);
            candidate.ImageFile = "image.png";
            candidate.Status = "Completed";
            candidate.Error = null;
            Save(candidate);
        }

        public GenerationCandidate Load(string id)
        {
            var path = Path.Combine(Folder(new GenerationCandidate { Id = id }), "candidate.json");
            return File.Exists(path) ? ReadCandidate(path) : null;
        }

        public GenerationCandidate LoadLatest()
        {
            if (!Directory.Exists(directory)) return null;
            var path = Directory.EnumerateDirectories(directory)
                .Where(folder => Guid.TryParseExact(Path.GetFileName(folder), "N", out _))
                .Select(folder => Path.Combine(folder, "candidate.json"))
                .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (path == null) return null;
            return ReadCandidate(path);
        }

        public IReadOnlyList<GenerationCandidate> LoadCompletedForCell(string characterId, string interactionId,
            string actionId, string reactionId, out string[] warnings) =>
            LoadForCell(characterId, interactionId, actionId, reactionId, out warnings)
                .Where(candidate => candidate.Status == "Completed").ToArray();

        public IReadOnlyList<GenerationCandidate> LoadForCell(string characterId, string interactionId,
            string actionId, string reactionId, out string[] warnings) =>
            LoadAll(out warnings).Where(candidate => candidate.CharacterId == characterId
                && candidate.InteractionId == interactionId && candidate.ActionId == actionId
                && candidate.ReactionId == reactionId).ToArray();

        public IReadOnlyList<GenerationCandidate> LoadAll(out string[] warnings)
        {
            var result = new List<GenerationCandidate>();
            var errors = new List<string>();
            if (Directory.Exists(directory))
            {
                foreach (var folder in Directory.EnumerateDirectories(directory)
                    .Where(path => Guid.TryParseExact(Path.GetFileName(path), "N", out _)))
                {
                    var path = Path.Combine(folder, "candidate.json");
                    if (!File.Exists(path)) continue;
                    try
                    {
                        var candidate = ReadCandidate(path);
                        result.Add(candidate);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                        || ex is JsonException || ex is InvalidDataException || ex is ArgumentException)
                    {
                        errors.Add(Path.GetFileName(folder) + "：" + ex.Message);
                    }
                }
            }
            warnings = errors.ToArray();
            return result.OrderByDescending(candidate => candidate.CreatedAt)
                .ThenBy(candidate => candidate.Id, StringComparer.Ordinal).ToArray();
        }

        private GenerationCandidate ReadCandidate(string path)
        {
            var candidate = JsonSerializer.Deserialize<GenerationCandidate>(File.ReadAllText(StudioStorage.ResolveDataFile(path)))
                ?? throw new InvalidDataException("生成候補の保存データが空です。");
            if (Path.GetDirectoryName(path) != Folder(candidate)
                || string.IsNullOrWhiteSpace(candidate.CharacterId) || string.IsNullOrWhiteSpace(candidate.InteractionId)
                || !InteractionAction.Ids.Contains(candidate.ActionId) || !InteractionReaction.Ids.Contains(candidate.ReactionId)
                || !new[] { "Prepared", "Sending", "Pending", "Completed", "Failed", "Unknown" }.Contains(candidate.Status))
                throw new InvalidDataException("生成候補の保存データが不正です。");
            return candidate;
        }
    }
}

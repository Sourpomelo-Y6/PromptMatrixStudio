using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.Services
{
    // This reader uses only the package folder, never the authoring data or ComfyUI.
    public static class GamePackageStorage
    {
        public static GamePackage Load(string directory)
        {
            var root = StudioStorage.ResolveDataFile(directory);
            var manifest = StudioStorage.ResolveDataFile(Path.Combine(root, "manifest.json"));
            var package = JsonSerializer.Deserialize<GamePackage>(File.ReadAllText(manifest, Encoding.UTF8));
            Validate(package);
            foreach (var scene in package.Scenes)
                foreach (var variant in scene.Variants)
                    ReadImage(ResolveImage(root, variant.Image));
            return package;
        }

        public static string ResolveImage(string directory, string relativePath)
        {
            // Exported paths use forward slashes and cannot escape the package root.
            if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)
                || relativePath.Contains("\\") || relativePath.Contains(":")
                || relativePath.Split('/').Any(part => part == ".." || part == "." || part.Length == 0))
                throw new InvalidDataException("パッケージの画像パスが不正です：" + relativePath);
            var root = StudioStorage.ResolveDataFile(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var path = StudioStorage.ResolveDataFile(Path.Combine(root, relativePath));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("画像がパッケージの範囲外です。");
            // Do not allow a junction or symlink to silently refer to external authoring files.
            for (var item = path; item.Length >= root.Length; item = Path.GetDirectoryName(item))
                if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("画像パスにリンクが含まれています。");
            return path;
        }

        public static BitmapImage ReadImage(string path)
        {
            using var stream = File.OpenRead(StudioStorage.ResolveDataFile(path));
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }

        public static void Validate(GamePackage package)
        {
            if (package == null || package.SchemaVersion != 1 || package.DefaultLanguage != "ja"
                || package.Scope?.Mode != "partial" || package.Scope.Cells == null || package.Scope.Cells.Count != 1
                || package.Scenes == null || package.Scenes.Count != 1)
                throw new InvalidDataException("1セル部分出力の版、言語、収録範囲が不正です。");
            CheckUnique(package.Features, f => f?.Id, "特徴");
            CheckUnique(package.Characters, c => c?.Id, "キャラクター");
            CheckUnique(package.Interactions, i => i?.Id, "交流");
            if (package.Characters.Count == 0 || package.Interactions.Count != 1)
                throw new InvalidDataException("キャラクターまたは交流が不足しています。");
            foreach (var feature in package.Features) CheckName(feature.Name, "特徴名");
            foreach (var character in package.Characters)
            {
                CheckName(character.Name, "キャラクター名");
                if (!Character.IsValidType(character.CharacterType)) throw new InvalidDataException("キャラクターの種類が不正です。");
                CheckReferences(character.FeatureIds, package.Features.Select(f => f.Id), "特徴");
                CheckReferences(character.PreferredFeatureIds, package.Features.Select(f => f.Id), "好みの特徴");
            }
            foreach (var interaction in package.Interactions)
            {
                CheckName(interaction.Name, "交流名");
                CheckUnique(interaction.Actions, a => a?.Id, "行動");
                CheckUnique(interaction.Reactions, r => r?.Id, "反応");
                foreach (var action in interaction.Actions)
                {
                    CheckName(action.Name, "行動名");
                    if (!InteractionAction.Ids.Contains(action.Id)) throw new InvalidDataException("行動IDが不正です。");
                }
                foreach (var reaction in interaction.Reactions)
                {
                    CheckName(reaction.Name, "反応名");
                    if (!InteractionReaction.Ids.Contains(reaction.Id)) throw new InvalidDataException("反応IDが不正です。");
                }
            }
            var scene = package.Scenes[0];
            var scope = package.Scope.Cells[0];
            if (scene == null || scope == null || scene.Key != scope.Key
                || !package.Characters.Any(c => c.Id == scene.CharacterId))
                throw new InvalidDataException("収録範囲とセルのキャラクター参照が不正です。");
            var type = package.Interactions.SingleOrDefault(i => i.Id == scene.InteractionId);
            if (type == null || !type.Actions.Any(a => a.Id == scene.ActionId) || !type.Reactions.Any(r => r.Id == scene.ReactionId))
                throw new InvalidDataException("セルの交流・行動・反応の参照が不正です。");
            CheckUnique(scene.Variants, v => v?.Id, "採用候補");
            if (scene.Variants.Count != 1) throw new InvalidDataException("採用した画像・文章1組が必要です。");
            foreach (var variant in scene.Variants)
            {
                if (variant.Dialogue == null || !variant.Dialogue.TryGetValue("ja", out var dialogue)
                    || variant.Narration == null || !variant.Narration.TryGetValue("ja", out var narration)
                    || string.IsNullOrWhiteSpace(dialogue) || string.IsNullOrWhiteSpace(narration))
                    throw new InvalidDataException("採用済みの日本語のセリフまたは描写文が不足しています。");
            }
        }

        private static void CheckName(string value, string label)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException(label + "が不足しています。");
        }
        private static void CheckUnique<T>(IEnumerable<T> items, Func<T, string> getId, string label)
        {
            if (items == null) throw new InvalidDataException(label + "一覧がありません。");
            var ids = items.Select(getId).ToArray();
            if (ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                throw new InvalidDataException(label + "のIDが空、または重複しています。");
        }
        private static void CheckReferences(List<string> ids, IEnumerable<string> registered, string label)
        {
            if (ids == null || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count || ids.Any(id => !registered.Contains(id)))
                throw new InvalidDataException(label + "の参照が未登録、または重複しています。");
        }

        public static string Export(string parentDirectory, GamePackage package, byte[] image)
        {
            Validate(package);
            var parent = StudioStorage.ResolveDataFile(parentDirectory);
            Directory.CreateDirectory(parent);
            var name = "cell-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var target = StudioStorage.ResolveDataFile(Path.Combine(parent, name));
            var staging = StudioStorage.ResolveDataFile(Path.Combine(parent, ".staging-" + Guid.NewGuid().ToString("N")));
            try
            {
                Directory.CreateDirectory(Path.Combine(staging, "images"));
                // Use a fixed managed image path, regardless of source names or character labels.
                package.Scenes[0].Variants[0].Image = "images/image.png";
                File.WriteAllBytes(StudioStorage.ResolveDataFile(Path.Combine(staging, "images", "image.png")), image);
                File.WriteAllText(StudioStorage.ResolveDataFile(Path.Combine(staging, "manifest.json")),
                    JsonSerializer.Serialize(package, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
                Load(staging);
                Directory.Move(staging, target);
                return target;
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }
    }
}

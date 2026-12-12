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
        public const int FullInteractionVersion = 3;
        public const string FullInteractionScope = "interaction";

        public static GamePackage Load(string directory)
        {
            var root = StudioStorage.ResolveDataFile(directory);
            var manifest = StudioStorage.ResolveDataFile(Path.Combine(root, "manifest.json"));
            var package = JsonSerializer.Deserialize<GamePackage>(File.ReadAllText(manifest, Encoding.UTF8));
            Validate(package);
            foreach (var image in package.Scenes.SelectMany(scene => scene.Variants).Select(variant => variant.Image).Distinct())
                ReadImage(ResolveImage(root, image));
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
            if (package == null || (package.SchemaVersion != 1 && package.SchemaVersion != 2 && package.SchemaVersion != FullInteractionVersion)
                || package.DefaultLanguage != "ja")
                throw new InvalidDataException("未対応の版または言語です。");
            if (package.SchemaVersion == 2 && package.RuleVersion != 1)
                throw new InvalidDataException("未対応の通常交流ルール版です。");
            var fullInteraction = package.SchemaVersion == FullInteractionVersion;
            if (fullInteraction && package.RuleVersion != 0)
                throw new InvalidDataException("交流全セル出力のルール版が不正です。");
            var maxCells = fullInteraction ? int.MaxValue : package.SchemaVersion == 1 ? 1 : 4;
            if (package.Scope?.Mode != (fullInteraction ? FullInteractionScope : "partial") || package.Scope.Cells == null || package.Scenes == null
                || package.Scenes.Count == 0 || package.Scenes.Count > maxCells)
                throw new InvalidDataException("パッケージの収録範囲が不正です。");
            CheckUnique(package.Scope.Cells, cell => cell?.Key, "収録宣言セル");
            CheckUnique(package.Scenes, cell => cell?.Key, "素材セル");
            if (!package.Scope.Cells.Select(cell => cell.Key).ToHashSet().SetEquals(package.Scenes.Select(cell => cell.Key)))
                throw new InvalidDataException("セルと収録範囲が一致しません。");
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
            if (package.SchemaVersion == 2)
            {
                var employeeId = package.Scenes[0].CharacterId;
                if (!package.Characters.Any(c => c.Id == employeeId && c.CharacterType == Character.EmployeeType)
                    || package.Scenes.Any(s => s.CharacterId != employeeId
                        || (s.ActionId != "match_partner" && s.ActionId != "move_intensely")
                        || (s.ReactionId != "normal" && s.ReactionId != "confused")))
                    throw new InvalidDataException("通常交流の従業員または行動・反応が不正です。");
            }
            foreach (var scene in package.Scenes)
                ValidateScene(package, scene);
            if (fullInteraction)
            {
                var employeeId = package.Scenes[0].CharacterId;
                var interaction = package.Interactions[0];
                // With unique cell IDs and valid references, the expected count guarantees complete coverage.
                if (!package.Characters.Any(c => c.Id == employeeId && c.CharacterType == Character.EmployeeType)
                    || package.Scenes.Any(scene => scene.CharacterId != employeeId)
                    || interaction.Reactions.Count != InteractionReaction.Ids.Length
                    || package.Scenes.Count != interaction.Actions.Count * interaction.Reactions.Count)
                    throw new InvalidDataException("従業員1人・交流1種類の全有効セルを収録してください。");
            }
        }

        private static void ValidateScene(GamePackage package, PackageScene scene)
        {
            if (!package.Characters.Any(c => c.Id == scene.CharacterId))
                throw new InvalidDataException("セルのキャラクターが未登録です。");
            var type = package.Interactions.SingleOrDefault(i => i.Id == scene.InteractionId);
            if (type == null || !type.Actions.Any(a => a.Id == scene.ActionId) || !type.Reactions.Any(r => r.Id == scene.ReactionId))
                throw new InvalidDataException("セルの交流・行動・反応の参照が不正です。");
            ValidateVariants(scene, package.SchemaVersion);
        }

        internal static void ValidateVariants(PackageScene scene, int version)
        {
            CheckUnique(scene.Variants, v => v?.Id, "採用候補");
            if (scene.Variants.Count != 1 && (version == 1 || scene.Variants.Count != 3))
                throw new InvalidDataException("採用した画像・文章が必要です。版2・版3では1案または3案を収録できます。");
            foreach (var variant in scene.Variants)
            {
                if (!HasJapaneseText(variant.Dialogue) || !HasJapaneseText(variant.Narration))
                    throw new InvalidDataException("採用済みの日本語のセリフまたは描写文が不足しています。");
                if (version == FullInteractionVersion && (variant.Image != scene.Variants[0].Image
                    || new[] { variant.CustomerDialogue, variant.PlayerDialogue, variant.PreDialogueNarration }
                        .Any(text => text != null && !HasJapaneseText(text))))
                    throw new InvalidDataException("採用案の画像参照、または相手役のセリフ・地の文が不正です。");
            }
        }

        private static bool HasJapaneseText(Dictionary<string, string> text) =>
            text != null && text.TryGetValue("ja", out var value) && !string.IsNullOrWhiteSpace(value);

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
            if (package?.SchemaVersion != 1)
                throw new InvalidDataException("この出力処理は版1専用です。");
            return Publish(parentDirectory, package, new[] { image });
        }

        public static string ExportNormalPlay(string parentDirectory, GamePackage package, IReadOnlyList<byte[]> images)
        {
            if (package?.SchemaVersion != 2)
                throw new InvalidDataException("通常交流の出力には版2が必要です。");
            Validate(package);
            // Both reactions have positive weight in every allowed state of rule version 1.
            foreach (var group in package.Scenes.GroupBy(scene => scene.ActionId))
                if (group.Count() != 2)
                    throw new InvalidDataException("通常交流に必要な反応素材が不足しています：" + group.Key);
            return Publish(parentDirectory, package, images);
        }

        public static string ExportInteraction(string parentDirectory, GamePackage package, IReadOnlyList<byte[]> images)
        {
            if (package?.SchemaVersion != FullInteractionVersion)
                throw new InvalidDataException("交流全セルの出力には版3が必要です。");
            return Publish(parentDirectory, package, images);
        }

        private static string Publish(string parentDirectory, GamePackage package, IReadOnlyList<byte[]> images)
        {
            Validate(package);
            if (images == null || images.Count != package.Scenes.Count)
                throw new InvalidDataException("セルと採用画像の件数が一致しません。");
            var parent = StudioStorage.ResolveDataFile(parentDirectory);
            Directory.CreateDirectory(parent);
            var prefix = package.SchemaVersion switch
            {
                1 => "cell-",
                FullInteractionVersion => "interaction-",
                _ => "normal-play-"
            };
            var name = prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var target = StudioStorage.ResolveDataFile(Path.Combine(parent, name));
            var staging = StudioStorage.ResolveDataFile(Path.Combine(parent, ".staging-" + Guid.NewGuid().ToString("N")));
            try
            {
                Directory.CreateDirectory(Path.Combine(staging, "images"));
                for (var i = 0; i < package.Scenes.Count; i++)
                {
                    var relative = package.SchemaVersion == 1 ? "images/image.png" : $"images/cell-{i + 1}.png";
                    foreach (var variant in package.Scenes[i].Variants) variant.Image = relative;
                    File.WriteAllBytes(StudioStorage.ResolveDataFile(Path.Combine(staging, relative)), images[i]);
                }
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

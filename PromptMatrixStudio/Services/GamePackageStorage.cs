using PromptMatrixStudio.Common;
using PromptMatrixGame.Rules;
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
        public const int IndependentTextVersion = 4;
        public const int PersonalityVersion = PersonalityContract.Schema;
        public static bool IsIndependent(int? version) => version == IndependentTextVersion || version == PersonalityVersion;
        public const string FullInteractionScope = "interaction";
        public const string AllInteractionsScope = "all";

        public static GamePackage Load(string directory)
        {
            var root = StudioStorage.ResolveDataFile(directory);
            var manifest = StudioStorage.ResolveDataFile(Path.Combine(root, "manifest.json"));
            var json = File.ReadAllText(manifest, Encoding.UTF8);
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("パッケージの形式が不正です。");
            var versions = new HashSet<string>();
            foreach (var field in document.RootElement.EnumerateObject())
                if ((field.Name == "personality_version" || field.Name == "schema_version" || field.Name == "rule_version" || field.Name == "switch_outs") && !versions.Add(field.Name))
                    throw new InvalidDataException(field.Name + " が重複しています。");
            if (document.RootElement.TryGetProperty("switch_outs", out var switches) && switches.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("区切り素材には配列が必要です。");
            if (switches.ValueKind == JsonValueKind.Array)
                foreach (var row in switches.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Object ||
                        row.EnumerateObject().GroupBy(p => p.Name).Any(group => group.Count() > 1) ||
                        (row.TryGetProperty("narration", out var text) && (text.ValueKind != JsonValueKind.Object ||
                            text.EnumerateObject().Count() != 1)))
                        throw new InvalidDataException("区切り素材の形式が不正です。");
                }
            var package = JsonSerializer.Deserialize<GamePackage>(json);
            Validate(package);
            foreach (var image in package.Scenes.SelectMany(scene => scene.Variants).Select(variant => variant.Image).Distinct())
                ReadImage(ResolveImage(root, image));
            if (package.SwitchOuts != null)
                foreach (var item in package.SwitchOuts) ReadImage(ResolveImage(root, item.Image));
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
            return DecodeImage(stream);
        }

        internal static BitmapImage DecodeImage(Stream stream)
        {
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
            if (package == null || package.SchemaVersion is not (1 or 2 or FullInteractionVersion or IndependentTextVersion or PersonalityVersion)
                || package.DefaultLanguage != "ja")
                throw new InvalidDataException("未対応の版または言語です。");
            var independent = IsIndependent(package.SchemaVersion);
            bool personality = package.SchemaVersion == PersonalityVersion;
            if (package.PersonalityVersion != (personality ? PersonalityContract.Version : 0))
                throw new InvalidDataException("個性の版 personality_version が不正です。");
            var complete = package.SchemaVersion == FullInteractionVersion || independent;
            if ((package.SchemaVersion == 2 || complete) && !NormalPlayPackage.Supports(package))
                throw new InvalidDataException($"未対応の通常交流ルール版です。版{package.SchemaVersion} / rule_version={package.RuleVersion}");
            var mode = package.Scope?.Mode;
            var all = complete && mode == AllInteractionsScope;
            var validMode = complete ? all || mode == FullInteractionScope : mode == "partial";
            var maxCells = complete ? int.MaxValue : package.SchemaVersion == 1 ? 1 : 4;
            if (!validMode || package.Scope.Cells == null || package.Scenes == null
                || package.Scenes.Count == 0 || package.Scenes.Count > maxCells)
                throw new InvalidDataException("パッケージの収録範囲が不正です。");
            CheckUnique(package.Scope.Cells, cell => cell?.Key, "収録宣言セル");
            CheckUnique(package.Scenes, cell => cell?.Key, "素材セル");
            if (!package.Scope.Cells.Select(cell => cell.Key).ToHashSet().SetEquals(package.Scenes.Select(cell => cell.Key)))
                throw new InvalidDataException("セルと収録範囲が一致しません。");
            CheckUnique(package.Features, f => f?.Id, "特徴");
            CheckUnique(package.Characters, c => c?.Id, "キャラクター");
            CheckUnique(package.Interactions, i => i?.Id, "交流");
            if (package.Characters.Count == 0 || package.Interactions.Count == 0 || (!all && package.Interactions.Count != 1))
                throw new InvalidDataException("キャラクターまたは交流が不足しています。");
            foreach (var feature in package.Features) CheckName(feature.Name, "特徴名");
            foreach (var character in package.Characters)
            {
                var error = PersonalityContract.Error(personality && character.CharacterType == Character.EmployeeType,
                    character.PersonalityId, character.ReactionStyleId, character.SkillId);
                if (error != null) throw new InvalidDataException(character.Id + " " + error);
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
                if (complete && (interaction.Actions.Count == 0 || interaction.Reactions.Count != InteractionReaction.Ids.Length))
                    throw new InvalidDataException(interaction.Name + "：有効な行動と全反応の定義が必要です。");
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
            var characterIds = package.Characters.Select(c => c.Id).ToHashSet();
            var interactions = package.Interactions.ToDictionary(i => i.Id);
            foreach (var scene in package.Scenes)
            {
                if (!characterIds.Contains(scene.CharacterId))
                    throw new InvalidDataException("セルのキャラクターが未登録です。");
                if (scene.InteractionId == null || !interactions.TryGetValue(scene.InteractionId, out var type)
                    || !type.Actions.Any(a => a.Id == scene.ActionId) || !type.Reactions.Any(r => r.Id == scene.ReactionId))
                    throw new InvalidDataException("セルの交流・行動・反応の参照が不正です。");
                ValidateVariants(scene, package.SchemaVersion);
            }
            if (complete) ValidateCompleteScope(package, all);
            if (independent) ValidateIndependentText(package);
            if (package.SwitchOuts == null) return;
            if (!independent || package.RuleVersion != 3) throw new InvalidDataException("区切り素材は版4／5・ルール版3専用です。");
            var seenSwitches = new HashSet<(string, string)>();
            foreach (var item in package.SwitchOuts)
            {
                if (item == null || !seenSwitches.Add((item.CharacterId, item.InteractionId)) ||
                    !package.Scenes.Any(s => s.CharacterId == item.CharacterId && s.InteractionId == item.InteractionId) ||
                    item.Image == null || !item.Image.StartsWith("images/", StringComparison.Ordinal) ||
                    item.Image.Contains('\\') || item.Image.Contains(':') ||
                    item.Image.Split('/').Any(p => p == "." || p == ".." || p.Length == 0) ||
                    (item.Narration != null && (item.Narration.Count != 1 || !item.Narration.TryGetValue("ja", out var ja) ||
                        string.IsNullOrWhiteSpace(ja))))
                    throw new InvalidDataException("区切り素材の担当・交流・画像・描写または重複を確認してください。");
            }
        }

        private static void ValidateIndependentText(GamePackage package)
        {
            if (package.PartnerDialogues == null || package.Narrations == null)
                throw new InvalidDataException("版4／5の相手のセリフ・語り一覧がありません。");
            foreach (var person in package.Characters)
            {
                if (person.CharacterType == Character.EmployeeType ? person.PartnerRole != null
                    : person.PartnerRole is not (Character.CustomerRole or Character.PlayerRole))
                    throw new InvalidDataException(person.Name + "：人物の種類と相手の役割が一致しません。");
            }

            var partners = package.Characters.Where(c => c.CharacterType == Character.CustomerOrPlayerType)
                .Select(c => c.Id).ToHashSet();
            var coordinates = package.Scenes.Select(s => (s.InteractionId, s.ActionId, s.ReactionId)).ToHashSet();
            CheckUnique(package.PartnerDialogues, d => d?.Key, "相手のセリフ");
            foreach (var row in package.PartnerDialogues)
            {
                if (!partners.Contains(row.CharacterId) || !coordinates.Contains((row.InteractionId, row.ActionId, row.ReactionId)))
                    throw new InvalidDataException("相手のセリフの人物・交流・行動・反応が収録範囲外です。");
                ValidateLines(row.Lines, "相手のセリフ");
            }

            var keys = package.Scenes.Select(s => s.Key).ToHashSet();
            var seen = new HashSet<(string, string)>();
            foreach (var row in package.Narrations)
            {
                if (row == null || !keys.Contains(row.Key) || row.Position is not ("before" or "after")
                    || !seen.Add((row.Key, row.Position)))
                    throw new InvalidDataException("語りの対象セル・挿入位置が不正、または重複しています。");
                ValidateLines(row.Lines, row.Position == "before" ? "発言前の描写" : "発言後の描写");
            }
        }

        private static void ValidateLines(List<Dictionary<string, string>> lines, string label)
        {
            if (lines == null || lines.Count is not (1 or 3) || !lines.All(HasJapaneseText)
                || lines.Select(l => l["ja"].Trim()).Distinct().Count() != lines.Count)
                throw new InvalidDataException(label + "には異なる日本語の文章が1案または3案必要です。");
        }

        private static void ValidateCompleteScope(GamePackage package, bool all)
        {
            var employeeIds = package.Characters.Where(c => c.CharacterType == Character.EmployeeType).Select(c => c.Id).ToHashSet();
            if (!all) employeeIds.IntersectWith(new[] { package.Scenes[0].CharacterId });
            // Unique, valid cell keys can reach this count only if every required combination is present.
            var requiredCells = employeeIds.Count * package.Interactions.Sum(i => (long)i.Actions.Count * i.Reactions.Count);
            if (package.Scenes.Count != requiredCells || package.Scenes.Any(s => !employeeIds.Contains(s.CharacterId)))
                throw new InvalidDataException(all ? "全従業員・全交流の全有効セルを収録してください。"
                    : "従業員1人・交流1種類の全有効セルを収録してください。");
        }

        internal static void ValidateVariants(PackageScene scene, int version)
        {
            CheckUnique(scene.Variants, v => v?.Id, "採用候補");
            if (scene.Variants.Count != 1 && (version == 1 || scene.Variants.Count != 3))
                throw new InvalidDataException("採用した画像・文章が必要です。版2～5では1案または3案を収録できます。");
            if (IsIndependent(version))
            {
                ValidateLines(scene.Variants.Select(v => v.Dialogue).ToList(), "従業員のセリフ");
                if (scene.Variants.Any(v => string.IsNullOrWhiteSpace(v.Image) || v.Image != scene.Variants[0].Image
                    || v.Narration != null || v.PreDialogueNarration != null || v.CustomerDialogue != null || v.PlayerDialogue != null))
                    throw new InvalidDataException("版4／5の採用画像が不一致、または旧形式の文章が含まれています。");
                return;
            }
            foreach (var variant in scene.Variants)
            {
                if (!HasJapaneseText(variant.Dialogue) || !HasJapaneseText(variant.Narration))
                    throw new InvalidDataException("採用済みの日本語のセリフまたは発言後の描写が不足しています。");
                if (version == FullInteractionVersion && (variant.Image != scene.Variants[0].Image
                    || new[] { variant.CustomerDialogue, variant.PlayerDialogue, variant.PreDialogueNarration }
                        .Any(text => text != null && !HasJapaneseText(text))))
                    throw new InvalidDataException("採用案の画像参照、または相手役のセリフ・発言前の描写が不正です。");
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
            if (package?.SchemaVersion is not (FullInteractionVersion or IndependentTextVersion or PersonalityVersion) || package.Scope?.Mode != FullInteractionScope)
                throw new InvalidDataException("交流全セルの出力には版3～5が必要です。");
            return Publish(parentDirectory, package, images);
        }

        internal static string ExportComplete(string parentDirectory, GamePackage package, Action<int, string> writeImage)
        {
            if (package?.SchemaVersion is not (FullInteractionVersion or IndependentTextVersion or PersonalityVersion))
                throw new InvalidDataException("全セルの出力には版3～5が必要です。");
            return Publish(parentDirectory, package, writeImage);
        }

        private static string Publish(string parentDirectory, GamePackage package, IReadOnlyList<byte[]> images)
        {
            if (images == null || images.Count != package?.Scenes?.Count)
                throw new InvalidDataException("セルと採用画像の件数が一致しません。");
            return Publish(parentDirectory, package, (index, path) => File.WriteAllBytes(path, images[index]));
        }

        private static string Publish(string parentDirectory, GamePackage package, Action<int, string> writeImage)
        {
            Validate(package);
            var parent = StudioStorage.ResolveDataFile(parentDirectory);
            Directory.CreateDirectory(parent);
            var prefix = package.SchemaVersion switch
            {
                1 => "cell-",
                PersonalityVersion => package.Scope.Mode == AllInteractionsScope ? "all-v5-" : "interaction-v5-",
                IndependentTextVersion => package.Scope.Mode == AllInteractionsScope ? "all-v4-" : "interaction-v4-",
                FullInteractionVersion => package.Scope.Mode == AllInteractionsScope ? "all-" : "interaction-",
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
                    writeImage(i, StudioStorage.ResolveDataFile(Path.Combine(staging, relative)));
                }
                if (package.SwitchOuts != null)
                    foreach (var item in package.SwitchOuts)
                    {
                        using var stream = new FileStream(StudioStorage.ResolveDataFile(Path.Combine(staging, item.Image)),
                            FileMode.CreateNew, FileAccess.Write);
                        stream.Write(item.Png ?? throw new InvalidDataException("区切り画像がありません。"));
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

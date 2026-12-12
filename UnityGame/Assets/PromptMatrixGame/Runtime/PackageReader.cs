using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace PromptMatrixGame
{
    // Field names follow the package export contract. Only Japanese is supported in this slice.
    [Serializable] public class Package { public int schema_version, rule_version; public Scene FindScene(Cell cell) => scenes.SingleOrDefault(scene => scene.Identity == cell.Identity); public string default_language; public Scope scope; public Feature[] features; public Character[] characters; public Interaction[] interaction_types; public Scene[] scenes; }
    [Serializable] public class Scope { public string mode; public Cell[] cells; }
    [Serializable] public class Cell { public string character_id, interaction_type_id, action_id, reaction_id; public (string, string, string, string) Identity => (character_id, interaction_type_id, action_id, reaction_id); public string Key => JsonUtility.ToJson(this); }
    [Serializable] public class Scene : Cell { public Variant[] variants; }
    [Serializable] public class Variant { public string id, image; public Japanese dialogue, narration, customer_dialogue, player_dialogue, pre_dialogue_narration; }
    [Serializable] public class Japanese { public string ja; }
    [Serializable] public class Feature { public string feature_id, name; }
    [Serializable] public class Character { public string character_id, name, character_type; public string[] feature_ids, preferred_feature_ids; }
    [Serializable] public class Interaction { public string interaction_type_id, name; public Label[] actions, reactions; }
    [Serializable] public class Label { public string id, name; }

    public static class PackageReader
    {
        public const int PreviewVersion = 3;
        public const string InteractionScope = "interaction";
        public const string AllScope = "all";
        private static readonly string[] Actions = { "start", "move_directly", "match_partner", "move_intensely", "feint_stop", "capture_heart", "open_heart", "capture_and_open" };
        private static readonly string[] Reactions = { "normal", "favorable", "eager", "refuse", "confused", "down" };
        public static string Resolve(string path)
        {
            var full = Path.GetFullPath(path);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var release = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PromptMatrixStudio", "Release"));
            if (full.Equals(release, StringComparison.OrdinalIgnoreCase) || full.StartsWith(release + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Debug版からReleaseデータにはアクセスできません。");
#endif
            return full;
        }
        public static Package Load(string manifest) => Load(manifest, out _);

        internal static Package Load(string manifest, out string fingerprint)
        {
            var path = Resolve(manifest);
            if (!Path.GetFileName(path).Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("manifest.jsonを指定してください。");
            var bytes = File.ReadAllBytes(path);
            using (var hash = System.Security.Cryptography.SHA256.Create())
                fingerprint = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            Package package;
            using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8))
                package = JsonUtility.FromJson<Package>(reader.ReadToEnd());
            Validate(package);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                foreach (var image in package.scenes.SelectMany(scene => scene.variants).Select(variant => variant.image).Distinct())
                    DecodeImage(texture, ImagePath(Path.GetDirectoryName(path), image));
            }
            finally { ReleaseImage(texture); }
            return package;
        }
        public static void Validate(Package p)
        {
            Require(p != null && (p.schema_version == 1 || p.schema_version == 2 || p.schema_version == PreviewVersion)
                && p.default_language == "ja", "未対応の版または言語です。");
            Require(p.schema_version != 2 || p.rule_version == 1, "未対応の通常交流ルール版です。");
            var preview = p.schema_version == PreviewVersion;
            Require(!preview || p.rule_version == 0, "交流全セル出力のルール版が不正です。");
            var mode = p.scope?.mode;
            var all = preview && mode == AllScope;
            var validMode = preview ? all || mode == InteractionScope : mode == "partial";
            var maxCells = preview ? int.MaxValue : p.schema_version == 1 ? 1 : 4;
            Require(validMode && p.scope.cells != null && p.scenes != null && p.scenes.Length > 0 && p.scenes.Length <= maxCells,
                "パッケージの収録範囲が不正です。");
            var scopeKeys = CellKeys(p.scope.cells, "収録宣言セル");
            Require(scopeKeys.SetEquals(CellKeys(p.scenes, "素材セル")), "セルと収録範囲が一致しません。");
            Unique(p.features, f => f?.feature_id, "特徴"); Unique(p.characters, c => c?.character_id, "キャラクター");
            Unique(p.interaction_types, i => i?.interaction_type_id, "交流");
            Require(p.characters.Length > 0 && p.interaction_types.Length > 0 && (all || p.interaction_types.Length == 1),
                "キャラクターまたは交流が不足しています。");
            foreach (var feature in p.features) Require(!string.IsNullOrWhiteSpace(feature.name), "特徴名がありません。");
            foreach (var c in p.characters)
            {
                Require(!string.IsNullOrWhiteSpace(c.name) && (c.character_type == "employee" || c.character_type == "customer_or_player"), "キャラクター名・種類が不正です。");
                References(c.feature_ids, p.features, "特徴"); References(c.preferred_feature_ids, p.features, "好みの特徴");
            }
            foreach (var type in p.interaction_types)
            {
                Require(!string.IsNullOrWhiteSpace(type.name), "交流名がありません。");
                Unique(type.actions, a => a?.id, "行動"); Unique(type.reactions, r => r?.id, "反応");
                Require(!preview || (type.actions.Length > 0 && type.reactions.Length == Reactions.Length),
                    type.name + "：有効な行動と全反応の定義が必要です。");
                foreach (var a in type.actions) Require(Actions.Contains(a.id) && !string.IsNullOrWhiteSpace(a.name), "行動が不正です。");
                foreach (var r in type.reactions) Require(Reactions.Contains(r.id) && !string.IsNullOrWhiteSpace(r.name), "反応が不正です。");
            }
            if (p.schema_version == 2)
            {
                var employeeId = p.scenes[0].character_id;
                Require(p.characters.Any(c => c.character_id == employeeId && c.character_type == "employee")
                    && p.scenes.All(s => s.character_id == employeeId
                        && (s.action_id == "match_partner" || s.action_id == "move_intensely")
                        && (s.reaction_id == "normal" || s.reaction_id == "confused")), "通常交流の従業員または行動・反応が不正です。");
            }
            var characterIds = p.characters.Select(c => c.character_id).ToHashSet();
            var interactions = p.interaction_types.ToDictionary(i => i.interaction_type_id);
            foreach (var scene in p.scenes)
            {
                Require(characterIds.Contains(scene.character_id), "セルのキャラクターが未登録です。");
                Require(scene.interaction_type_id != null && interactions.TryGetValue(scene.interaction_type_id, out var type)
                    && type.actions.Any(a => a.id == scene.action_id) && type.reactions.Any(r => r.id == scene.reaction_id),
                    "セルの交流・行動・反応が未登録です。");
                ValidateVariants(p.schema_version, scene);
            }
            if (preview)
            {
                var employees = p.characters.Where(c => c.character_type == "employee").Select(c => c.character_id).ToHashSet();
                if (!all) employees.IntersectWith(new[] { p.scenes[0].character_id });
                // Unique, valid keys reach this count only when every employee and interaction combination is complete.
                var required = employees.Count * p.interaction_types.Sum(i => (long)i.actions.Length * i.reactions.Length);
                Require(p.scenes.Length == required && p.scenes.All(s => employees.Contains(s.character_id)),
                    "全有効セルを収録してください。");
            }
        }

        private static System.Collections.Generic.HashSet<(string, string, string, string)> CellKeys(Cell[] cells, string label)
        {
            var keys = new System.Collections.Generic.HashSet<(string, string, string, string)>();
            foreach (var cell in cells)
                Require(cell != null && keys.Add(cell.Identity), label + "が空または重複しています。");
            return keys;
        }

        private static void ValidateVariants(int version, Scene scene)
        {
            Unique(scene.variants, v => v?.id, "採用候補");
            Require(scene.variants.Length == 1 || (version != 1 && scene.variants.Length == 3),
                "採用した画像・文章が必要です。版2・版3では1案または3案を収録できます。");
            foreach (var variant in scene.variants)
            {
                Require(!string.IsNullOrWhiteSpace(variant.dialogue?.ja) && !string.IsNullOrWhiteSpace(variant.narration?.ja),
                    "採用した日本語文章が不足しています。");
                Require(version != PreviewVersion || (variant.image == scene.variants[0].image
                    && ValidOptional(variant.customer_dialogue) && ValidOptional(variant.player_dialogue) && ValidOptional(variant.pre_dialogue_narration)),
                    "採用案の画像参照、または相手役のセリフ・地の文が不正です。");
            }
        }
        // JsonUtility can represent an omitted nested field as an empty Japanese object.
        private static bool ValidOptional(Japanese text) => string.IsNullOrEmpty(text?.ja) || !string.IsNullOrWhiteSpace(text.ja);
        private static void Unique<T>(T[] values, Func<T, string> getId, string name)
        {
            Require(values != null, name + "一覧がありません。");
            var ids = values.Select(getId).ToArray();
            Require(!ids.Any(string.IsNullOrWhiteSpace) && ids.Distinct(StringComparer.Ordinal).Count() == ids.Length, name + "IDが空または重複しています。");
        }
        private static void References(string[] ids, Feature[] features, string name)
        {
            Require(ids != null && ids.Distinct(StringComparer.Ordinal).Count() == ids.Length && ids.All(id => features.Any(f => f.feature_id == id)), name + "の参照が未登録または重複しています。");
        }
        private static void Require(bool valid, string message) { if (!valid) throw new InvalidDataException(message); }
        public static string ImagePath(string directory, string relative)
        {
            Require(!string.IsNullOrWhiteSpace(relative) && !Path.IsPathRooted(relative) && !relative.Contains("\\") && !relative.Contains(":")
                && !relative.Split('/').Any(p => p == ".." || p == "." || p.Length == 0), "画像パスがパッケージの範囲外または不正です。");
            var root = Resolve(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var path = Resolve(Path.Combine(root, relative));
            Require(path.StartsWith(root, StringComparison.OrdinalIgnoreCase), "画像がパッケージ外です。");
            for (var item = path; item.Length >= root.Length; item = Path.GetDirectoryName(item))
                Require((File.GetAttributes(item) & FileAttributes.ReparsePoint) == 0, "画像パスにリンクが含まれています。");
            return path;
        }
        public static Texture2D ReadImage(string path)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                DecodeImage(texture, path);
                return texture;
            }
            catch { ReleaseImage(texture); throw; }
        }
        private static void DecodeImage(Texture2D texture, string path)
        {
            var bytes = File.ReadAllBytes(Resolve(path));
            if (!ImageConversion.LoadImage(texture, bytes)) throw new InvalidDataException("採用画像が壊れています。");
        }
        public static void ReleaseImage(Texture2D texture)
        {
            if (texture == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture); else UnityEngine.Object.DestroyImmediate(texture);
        }
        public static bool IsDataError(Exception ex) => ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is ArgumentException
            || ex is InvalidOperationException || ex is NotSupportedException || ex is FormatException || ex is System.Security.SecurityException;
    }
}

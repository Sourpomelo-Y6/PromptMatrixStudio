using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Runtime.Serialization.Json;
using System.Xml;
using UnityEngine;

namespace PromptMatrixGame
{
    // Field names follow the package export contract. Only Japanese is supported in this slice.
    [Serializable] public class Package { public int schema_version, rule_version, personality_version; public Scene FindScene(Cell cell) => scenes.SingleOrDefault(scene => scene.Identity == cell.Identity); public string default_language; public Scope scope; public Feature[] features; public Character[] characters; public Interaction[] interaction_types; public Scene[] scenes;
        public SwitchOut[] switch_outs;
        public TextTrack[] partner_dialogues;
        public Narration[] narrations;
        public bool Independent => schema_version == PackageReader.IndependentVersion || schema_version == Rules.PersonalityContract.Schema;
        public bool FullInteraction => Independent || schema_version == PackageReader.PreviewVersion;
    }
    [Serializable] public class TextTrack : Cell { public Japanese[] lines; }
    [Serializable] public class Narration : TextTrack { public string position; }
    [Serializable] public class Scope { public string mode; public Cell[] cells; }
    [Serializable] public class Cell { public string character_id, interaction_type_id, action_id, reaction_id; public (string, string, string, string) Identity => (character_id, interaction_type_id, action_id, reaction_id); public string Key => JsonUtility.ToJson(this); }
    [Serializable] public class Scene : Cell { public Variant[] variants; }
    [Serializable] public class Variant { public string id, image; public Japanese dialogue, narration, customer_dialogue, player_dialogue, pre_dialogue_narration; }
    [Serializable] public class SwitchOut { public string character_id, interaction_type_id, image; public Japanese narration; }
    [Serializable] public class Japanese { public string ja; }
    [Serializable] public class Feature { public string feature_id, name; }
    [Serializable] public class Character { public string character_id, name, character_type, partner_role, personality_id, reaction_style_id, skill_id; public string[] feature_ids, preferred_feature_ids; }
    [Serializable] public class Interaction { public string interaction_type_id, name; public Label[] actions, reactions; }
    [Serializable] public class Label { public string id, name; }

    public static class PackageReader
    {
        public const int PreviewVersion = 3;
        public const int IndependentVersion = 4;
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
            {
                var json = reader.ReadToEnd();
                package = JsonUtility.FromJson<Package>(json);
                if (package != null) ValidateVersions(json, package);
            }
            Validate(package);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                foreach (var image in package.scenes.SelectMany(scene => scene.variants).Select(variant => variant.image)
                    .Concat((package.switch_outs ?? Array.Empty<SwitchOut>()).Select(x => x.image)).Distinct())
                    DecodeImage(texture, ImagePath(Path.GetDirectoryName(path), image));
            }
            finally { ReleaseImage(texture); }
            return package;
        }
        // JsonUtility can silently coerce a string, fraction or null to an integer.
        // Check the original top-level tokens so invalid versions cannot silently select another rule.
        private static void ValidateVersions(string json, Package package)
        {
            bool schema = false, rule = false, personality = false, switches = false;
            try
            {
                using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), XmlDictionaryReaderQuotas.Max);
                while (reader.Read())
                {
                    if (reader.Depth != 1 || reader.NodeType != XmlNodeType.Element) continue;
                    var key = reader.LocalName;
                    if (key == "switch_outs")
                    {
                        Require(!switches && package.rule_version == 3 && package.Independent &&
                            reader.GetAttribute("type") == "array", "区切り素材の形式が不正です。");
                        switches = true;
                        using var rows = reader.ReadSubtree();
                        var fields = new System.Collections.Generic.HashSet<string>();
                        bool ja = false;
                        int index = -1;
                        while (rows.Read())
                        {
                            if (rows.NodeType == XmlNodeType.EndElement && rows.Depth == 1)
                            {
                                Require(package.switch_outs != null && index < package.switch_outs.Length &&
                                    package.switch_outs[index] != null, "区切り素材が不正です。");
                                // Unity can materialize an empty object even for an omitted optional field.
                                if (!fields.Contains("narration")) package.switch_outs[index].narration = null;
                                else Require(ja, "描写の日本語がありません。");
                            }
                            if (rows.NodeType != XmlNodeType.Element) continue;
                            if (rows.Depth == 1)
                            {
                                Require(rows.GetAttribute("type") == "object", "区切り素材が不正です。");
                                index++;
                                fields.Clear();
                            }
                            if (rows.Depth == 2)
                            {
                                Require(fields.Add(rows.LocalName), "区切り素材の重複項目です。");
                                if (rows.LocalName == "character_id" || rows.LocalName == "interaction_type_id" ||
                                    rows.LocalName == "image") Require(rows.GetAttribute("type") == "string", "区切り素材には文字列が必要です。");
                                if (rows.LocalName == "narration")
                                {
                                    Require(rows.GetAttribute("type") == "object", "描写が不正です。");
                                    ja = false;
                                }
                            }
                            if (rows.Depth == 3)
                            {
                                Require(!ja && rows.LocalName == "ja" && rows.GetAttribute("type") == "string", "描写が不正です。");
                                ja = true;
                            }
                        }
                        Require((package.switch_outs?.Length ?? 0) == index + 1, "区切り素材の件数が不正です。");
                        continue;
                    }
                    if (key != "schema_version" && key != "rule_version" && key != "personality_version") continue;
                    bool isPersonality = key == "personality_version";
                    bool isRule = key == "rule_version";
                    Require(!(isPersonality ? personality : isRule ? rule : schema) && reader.GetAttribute("type") == "number",
                        key + " は重複しない整数で指定してください。");
                    reader.ReadStartElement();
                    Require(int.TryParse(reader.ReadContentAsString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
                        && value == (isPersonality ? package.personality_version : isRule ? package.rule_version : package.schema_version), key + " は整数で指定してください。");
                    if (isPersonality) personality = true;
                    else if (isRule) rule = true;
                    else schema = true;
                }
            }
            catch (XmlException ex) { throw new InvalidDataException("パッケージの版を確認できません。", ex); }
        }

        public static void Validate(Package p)
        {
            Require(p != null && (p.schema_version == 1 || p.schema_version == 2 || p.FullInteraction)
                && p.default_language == "ja", "未対応の版または言語です。");
            var preview = p.FullInteraction;
            bool hasPersonality = p.schema_version == Rules.PersonalityContract.Schema;
            Require(p.personality_version == (hasPersonality ? Rules.PersonalityContract.Version : 0),
                "個性の版 personality_version が不正です。");
            Require((p.schema_version != 2 && !preview) || NormalPlayPackage.Supports(p), $"未対応の通常交流ルール版です。版{p.schema_version} / rule_version={p.rule_version}");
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
                var error = Rules.PersonalityContract.Error(hasPersonality && c.character_type == "employee",
                    c.personality_id, c.reaction_style_id, c.skill_id);
                Require(error == null, c.character_id + " " + error);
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
            if (p.Independent) ValidateIndependent(p);
            var keys = new System.Collections.Generic.HashSet<(string, string)>();
            foreach (var item in p.switch_outs ?? Array.Empty<SwitchOut>())
                Require(p.Independent && p.rule_version == 3 && item != null &&
                    keys.Add((item.character_id, item.interaction_type_id)) &&
                    p.scenes.Any(s => s.character_id == item.character_id && s.interaction_type_id == item.interaction_type_id) &&
                    item.image != null && item.image.StartsWith("images/", StringComparison.Ordinal) &&
                    !item.image.Contains(":") && !item.image.Contains("\\") &&
                    !item.image.Split('/').Any(x => x == "." || x == ".." || x.Length == 0) &&
                    (item.narration == null || !string.IsNullOrWhiteSpace(item.narration.ja)), "区切り素材の指定が不正です。");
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

        private static void ValidateIndependent(Package p)
        {
            Require(p.partner_dialogues != null && p.narrations != null, "版4／5の文章一覧がありません。");
            foreach (var c in p.characters)
                Require(c.character_type == "employee" ? string.IsNullOrEmpty(c.partner_role)
                    : c.partner_role == "customer" || c.partner_role == "player", "相手役が不正です。");
            var partners = p.characters.Where(c => c.character_type == "customer_or_player").Select(c => c.character_id).ToHashSet();
            var coordinates = p.scenes.Select(s => (s.interaction_type_id, s.action_id, s.reaction_id)).ToHashSet();
            CellKeys(p.partner_dialogues, "相手のセリフ");
            foreach (var row in p.partner_dialogues)
            {
                Require(partners.Contains(row.character_id) && coordinates.Contains((row.interaction_type_id, row.action_id, row.reaction_id)),
                    "相手のセリフが収録範囲外です。");
                ValidateLines(row.lines);
            }
            var cells = p.scenes.Select(s => s.Identity).ToHashSet();
            var seen = new System.Collections.Generic.HashSet<((string, string, string, string), string)>();
            foreach (var row in p.narrations)
            {
                Require(row != null && cells.Contains(row.Identity) && (row.position == "before" || row.position == "after")
                    && seen.Add((row.Identity, row.position)), "語りの対象セル・挿入位置が不正、または重複しています。");
                ValidateLines(row.lines);
            }
        }

        private static void ValidateLines(Japanese[] lines)
        {
            Require(lines != null && (lines.Length == 1 || lines.Length == 3)
                && lines.All(line => !string.IsNullOrWhiteSpace(line?.ja))
                && lines.Select(line => line.ja.Trim()).Distinct().Count() == lines.Length,
                "異なる日本語の文章が1案または3案必要です。");
        }

        private static void ValidateVariants(int version, Scene scene)
        {
            Unique(scene.variants, v => v?.id, "採用候補");
            Require(scene.variants.Length == 1 || (version != 1 && scene.variants.Length == 3),
                "採用した画像・文章が必要です。版2～4では1案または3案を収録できます。");
            if (version == IndependentVersion || version == Rules.PersonalityContract.Schema)
            {
                ValidateLines(scene.variants.Select(v => v.dialogue).ToArray());
                foreach (var v in scene.variants)
                    Require(!string.IsNullOrWhiteSpace(v.image) && v.image == scene.variants[0].image
                        && new[] { v.narration, v.customer_dialogue, v.player_dialogue, v.pre_dialogue_narration }
                            .All(text => string.IsNullOrEmpty(text?.ja)), "版4／5の採用画像が不一致、または旧形式の文章が含まれています。");
                return;
            }
            foreach (var variant in scene.variants)
            {
                Require(!string.IsNullOrWhiteSpace(variant.dialogue?.ja) && !string.IsNullOrWhiteSpace(variant.narration?.ja),
                    "採用した日本語文章が不足しています。");
                Require(version != PreviewVersion || (variant.image == scene.variants[0].image
                    && ValidOptional(variant.customer_dialogue) && ValidOptional(variant.player_dialogue) && ValidOptional(variant.pre_dialogue_narration)),
                    "採用案の画像参照、または相手役のセリフ・発言前の描写が不正です。");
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

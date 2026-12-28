using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace PromptMatrixStudio.Models
{
    public class GamePackage
    {
        [JsonPropertyName("schema_version")] public int SchemaVersion { get; set; }
        [JsonPropertyName("personality_version"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PersonalityVersion { get; set; }
        [JsonPropertyName("default_language")] public string DefaultLanguage { get; set; }
        [JsonPropertyName("rule_version"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int RuleVersion { get; set; }
        public PackageScene FindScene(PackageCell cell) => Scenes.SingleOrDefault(scene => scene.Key == cell.Key);
        [JsonPropertyName("scope")] public PackageScope Scope { get; set; }
        [JsonPropertyName("features")] public List<PackageFeature> Features { get; set; }
        [JsonPropertyName("characters")] public List<PackageCharacter> Characters { get; set; }
        [JsonPropertyName("interaction_types")] public List<PackageInteraction> Interactions { get; set; }
        [JsonPropertyName("partner_dialogues"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<PackageLines> PartnerDialogues { get; set; }
        [JsonPropertyName("narrations"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<PackageNarration> Narrations { get; set; }
        [JsonPropertyName("switch_outs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<PackageSwitchOut> SwitchOuts { get; set; }
        [JsonPropertyName("scenes")] public List<PackageScene> Scenes { get; set; }
    }
    public class PackageSwitchOut
    {
        [JsonPropertyName("character_id")] public string CharacterId { get; set; }
        [JsonPropertyName("interaction_type_id")] public string InteractionId { get; set; }
        [JsonPropertyName("image")] public string Image { get; set; }
        [JsonPropertyName("narration"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string> Narration { get; set; }
        [JsonIgnore] public byte[] Png { get; set; }
    }
    public class PackageScope
    {
        [JsonPropertyName("mode")] public string Mode { get; set; }
        [JsonPropertyName("cells")] public List<PackageCell> Cells { get; set; }
    }
    public class PackageCell
    {
        [JsonPropertyName("character_id")] public string CharacterId { get; set; }
        [JsonPropertyName("interaction_type_id")] public string InteractionId { get; set; }
        [JsonPropertyName("action_id")] public string ActionId { get; set; }
        [JsonPropertyName("reaction_id")] public string ReactionId { get; set; }
        [JsonIgnore] public string Key => System.Text.Json.JsonSerializer.Serialize(new[] { CharacterId, InteractionId, ActionId, ReactionId });
    }
    // In partner_dialogues the character_id belongs to the speaker, independent of the employee.
    public class PackageLines : PackageCell
    {
        [JsonPropertyName("lines")] public List<Dictionary<string, string>> Lines { get; set; }
    }
    public class PackageNarration : PackageLines
    {
        [JsonPropertyName("position")] public string Position { get; set; }
    }
    public class PackageScene : PackageCell
    {
        [JsonPropertyName("variants")] public List<PackageVariant> Variants { get; set; }
    }
    public class PackageVariant
    {
        [JsonPropertyName("id")] public string Id { get; set; }
        [JsonPropertyName("image")] public string Image { get; set; }
        [JsonPropertyName("dialogue")] public Dictionary<string, string> Dialogue { get; set; }
        [JsonPropertyName("narration"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string, string> Narration { get; set; }
        [JsonPropertyName("customer_dialogue"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string> CustomerDialogue { get; set; }
        [JsonPropertyName("player_dialogue"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string> PlayerDialogue { get; set; }
        [JsonPropertyName("pre_dialogue_narration"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string> PreDialogueNarration { get; set; }
    }
    public class PackageFeature
    {
        [JsonPropertyName("feature_id")] public string Id { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; }
    }
    public class PackageCharacter
    {
        [JsonPropertyName("character_id")] public string Id { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; }
        [JsonPropertyName("partner_role"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string PartnerRole { get; set; }
        [JsonPropertyName("character_type")] public string CharacterType { get; set; }
        [JsonPropertyName("personality_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string PersonalityId { get; set; }
        [JsonPropertyName("reaction_style_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string ReactionStyleId { get; set; }
        [JsonPropertyName("skill_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string SkillId { get; set; }
        [JsonPropertyName("feature_ids")] public List<string> FeatureIds { get; set; }
        [JsonPropertyName("preferred_feature_ids")] public List<string> PreferredFeatureIds { get; set; }
    }
    public class PackageInteraction
    {
        [JsonPropertyName("interaction_type_id")] public string Id { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; }
        [JsonPropertyName("actions")] public List<PackageLabel> Actions { get; set; }
        [JsonPropertyName("reactions")] public List<PackageLabel> Reactions { get; set; }
    }
    public class PackageLabel
    {
        [JsonPropertyName("id")] public string Id { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; }
    }
}

using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixStudio.Models
{
    public sealed record PackageSceneLine(string Speaker, string Text);

    internal static class PackageSceneText
    {
        internal static IReadOnlyList<KeyValuePair<bool, string>> Roles { get; } = new[]
        {
            new KeyValuePair<bool, string>(false, "客"),
            new KeyValuePair<bool, string>(true, "プレイヤー")
        };

        // Resolve each track independently for one cell visit without changing the manifest.
        internal static IReadOnlyList<PackageVariant> Resolve(GamePackage package, PackageScene scene, PackageCharacter partner)
        {
            if (package.SchemaVersion != Services.GamePackageStorage.IndependentTextVersion) return scene.Variants;
            bool Matches(PackageCell cell) => cell.InteractionId == scene.InteractionId
                && cell.ActionId == scene.ActionId && cell.ReactionId == scene.ReactionId;
            var speech = package.PartnerDialogues.SingleOrDefault(x => x.CharacterId == partner?.Id && Matches(x));
            PackageLines Narration(string position) => package.Narrations.SingleOrDefault(x =>
                x.CharacterId == scene.CharacterId && Matches(x) && x.Position == position);
            var before = Narration("before");
            var after = Narration("after");
            var count = new[] { scene.Variants.Count, speech?.Lines.Count ?? 0, before?.Lines.Count ?? 0, after?.Lines.Count ?? 0 }.Max();
            var result = new List<PackageVariant>(count);
            for (int i = 0; i < count; i++)
            {
                Dictionary<string, string> Pick(PackageLines track) => track?.Lines[i % track.Lines.Count];
                var employee = scene.Variants[i % scene.Variants.Count];
                result.Add(new PackageVariant
                {
                    Id = employee.Id, Image = employee.Image, Dialogue = employee.Dialogue,
                    CustomerDialogue = partner?.PartnerRole == Character.CustomerRole ? Pick(speech) : null,
                    PlayerDialogue = partner?.PartnerRole == Character.PlayerRole ? Pick(speech) : null,
                    PreDialogueNarration = Pick(before), Narration = Pick(after)
                });
            }
            return result;
        }

        internal static IReadOnlyList<PackageSceneLine> Read(PackageVariant variant, string employeeName, bool isPlayer)
        {
            var lines = new List<PackageSceneLine>(4);
            void Add(string speaker, Dictionary<string, string> text)
            {
                if (text != null && text.TryGetValue("ja", out var value) && !string.IsNullOrWhiteSpace(value))
                    lines.Add(new PackageSceneLine(speaker, value));
            }

            Add(isPlayer ? "プレイヤー" : "客", isPlayer ? variant.PlayerDialogue : variant.CustomerDialogue);
            Add("発言前の描写", variant.PreDialogueNarration);
            Add(employeeName, variant.Dialogue);
            Add("発言後の描写", variant.Narration);
            return lines;
        }
    }
}

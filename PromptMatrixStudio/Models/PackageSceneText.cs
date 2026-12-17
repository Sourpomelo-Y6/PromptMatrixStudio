using System.Collections.Generic;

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

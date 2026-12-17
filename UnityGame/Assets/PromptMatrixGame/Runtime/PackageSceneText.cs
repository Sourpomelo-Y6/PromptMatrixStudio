using System.Collections.Generic;

namespace PromptMatrixGame
{
    internal static class PackageSceneText
    {
        internal static IEnumerable<(string Speaker, string Text)> Read(Variant variant, string employeeName, bool isPlayer)
        {
            var opening = isPlayer ? variant.player_dialogue?.ja : variant.customer_dialogue?.ja;
            if (!string.IsNullOrWhiteSpace(opening)) yield return (isPlayer ? "プレイヤー" : "客", opening);
            var before = variant.pre_dialogue_narration?.ja;
            if (!string.IsNullOrWhiteSpace(before)) yield return ("発言前の描写", before);
            yield return (employeeName, variant.dialogue.ja);
            yield return ("発言後の描写", variant.narration.ja);
        }
    }
}

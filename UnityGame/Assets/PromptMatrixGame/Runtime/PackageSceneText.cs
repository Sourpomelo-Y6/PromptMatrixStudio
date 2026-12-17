using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame
{
    internal static class PackageSceneText
    {
        internal static Variant[] Resolve(Package package, Scene scene, Character partner)
        {
            if (!package.Independent) return scene.variants;
            var speech = package.partner_dialogues.SingleOrDefault(row => row.Identity ==
                (partner?.character_id, scene.interaction_type_id, scene.action_id, scene.reaction_id));
            Narration Find(string position) => package.narrations.SingleOrDefault(row =>
                row.Identity == scene.Identity && row.position == position);
            var before = Find("before");
            var after = Find("after");
            var count = new[] { scene.variants.Length, speech?.lines.Length ?? 0,
                before?.lines.Length ?? 0, after?.lines.Length ?? 0 }.Max();
            var result = new Variant[count];
            for (int i = 0; i < count; i++)
            {
                Japanese Pick(TextTrack track) => track?.lines[i % track.lines.Length];
                var employee = scene.variants[i % scene.variants.Length];
                result[i] = new Variant
                {
                    id = employee.id, image = employee.image, dialogue = employee.dialogue,
                    customer_dialogue = partner?.partner_role == "customer" ? Pick(speech) : null,
                    player_dialogue = partner?.partner_role == "player" ? Pick(speech) : null,
                    pre_dialogue_narration = Pick(before), narration = Pick(after)
                };
            }
            return result;
        }

        internal static IEnumerable<(string Speaker, string Text)> Read(Variant variant, string employeeName, bool isPlayer)
        {
            var opening = isPlayer ? variant.player_dialogue?.ja : variant.customer_dialogue?.ja;
            if (!string.IsNullOrWhiteSpace(opening)) yield return (isPlayer ? "プレイヤー" : "客", opening);
            var before = variant.pre_dialogue_narration?.ja;
            if (!string.IsNullOrWhiteSpace(before)) yield return ("発言前の描写", before);
            yield return (employeeName, variant.dialogue.ja);
            if (!string.IsNullOrWhiteSpace(variant.narration?.ja)) yield return ("発言後の描写", variant.narration.ja);
        }
    }
}

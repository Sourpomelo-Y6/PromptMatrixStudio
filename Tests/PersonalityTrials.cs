using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Globalization;
using static PromptMatrixGame.Rules.NormalPlayRulesV2;

namespace PromptMatrixGame.Rules
{
    public static class PersonalityTrials
    {
        // Use the production state transition without changing the game assembly.
        delegate NormalPlayStateV2 Transition(NormalPlayStateV2 s, string action, string reaction,
            uint seed, bool specials, int limit, out int? open);
        static readonly Transition AdvanceTurn = (Transition)typeof(NormalPlayRulesV2)
            .GetMethod("AdvanceWithLimit", BindingFlags.NonPublic | BindingFlags.Static)
            .CreateDelegate(typeof(Transition));

        public static IEnumerable<string> Run(int count, bool mixed = false)
        {
            yield return (mixed ? "points" : "match") + ",policy,profile,mode,n,score,fee,turns,fired,shifted,normal,favorable,eager,confused,refuse,down";
            foreach (int points in mixed ? new[] { 0, 3, 5, 8 } : new[] { 0, 8 })
            foreach (string policy in mixed ? new[] { "DM", "MD", "MDFI", "IMDM" } : new[] { Direct, Match, Intense })
            foreach (int profile in new[] { 1, -1 })
            foreach (string mode in new[] { "base", "trait", "skill", "both", "strong", "half", "late" })
            {
                bool match = points > 0;
                if (mixed && !((profile == 1 && (mode == "base" || mode == "both")) || mode == "late")) continue;
                if (profile == 1 && (mode == "half" || mode == "late")) continue;
                long score = 0, fee = 0, turns = 0, fired = 0, shifted = 0;
                var reactions = new int[6];
                for (int i = 1; i <= count; i++)
                {
                    var s = new NormalPlayStateV2(match, unchecked((uint)i * 2654435761u),
                        0, 17, 0, 0, 0, null, null, null, false, NormalPlayEndV2.None);
                    var history = new List<NormalPlayTurnV2>();
                    while (s.End == NormalPlayEndV2.None)
                    {
                        string wanted = mixed ? policy[s.Turns % policy.Length] switch
                        {
                            'D' => Direct, 'M' => Match, 'F' => Feint, 'I' => Intense,
                            _ => throw new InvalidOperationException()
                        } : policy;
                        string action = Check(s, wanted) == ActionBlockV2.None ? wanted : Match;
                        var original = PreviewWithLimit(s, action, true, 10);
                        var w = original.Weights.ToArray();
                        int phase = s.Turns < 5 ? 1 : -1;
                        bool fire = (mode != "base" && mode != "trait")
                            && s.Turns == (profile == 1 ? 0 : 5);
                        if (fire) fired++;
                        int delta = mode == "trait" || mode == "both" || mode == "strong" ? phase * profile * 4 : 0;
                        if (mode == "half" || mode == "late")
                            delta = phase == -1 ? 4 : (mode == "half" ? -2 : 0);
                        if (fire) delta += 8;
                        if (mode == "strong") delta *= 2;
                        // Transfer weight between normal and favorable, preserving total and support.
                        int from = delta > 0 ? 0 : 1, to = 1 - from;
                        int change = w[to] == 0 ? 0 : Math.Max(0, Math.Min(Math.Abs(delta),
                            Math.Min(w[from] - 1, 100 - w[to])));
                        w[from] -= change;
                        w[to] += change;
                        string reaction = SelectReaction(w, original.Roll);
                        if (reaction != original.ReactionId) shifted++;
                        int index = Array.IndexOf(Reactions.ToArray(), reaction);
                        reactions[index]++;
                        var next = AdvanceTurn(s, action, reaction, original.ReactionSeed, true, 10, out var open);
                        if (mode == "base" && (reaction != original.ReactionId || open != original.OpenRoll
                            || next.Seed != original.After.Seed)) throw new InvalidOperationException();
                        history.Add(new NormalPlayTurnV2(s, next, w, original.Roll, original.ReactionSeed, open));
                        s = next;
                    }
                    var result = new NormalPlayScoreV2(s, history, 10, history.Count, mixed ? points : (int?)null);
                    score += result.Total;
                    fee += result.Fee;
                    turns += history.Count;
                }
                string Mean(long value) => (value / (double)count).ToString("F4", CultureInfo.InvariantCulture);
                yield return $"{(mixed ? points.ToString() : match.ToString())},{policy},{profile},{mode},{count},{Mean(score)},{Mean(fee)},{Mean(turns)},{fired},{shifted}," + string.Join(",", reactions);
            }
        }
    }
}

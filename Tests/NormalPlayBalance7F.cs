using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;
using Trial7D;

namespace Trial7F
{
    public sealed class Detail
    {
        public string Policy;
        public bool Affinity;
        public int Samples, Turns, Draws, RetryDraws, CaptureAvailable, Separate, TogetherRefused;
        public int SpecialRefused, RecoveryMoves, LastTurnExhausted, CaptureWithDraw, CaptureAfterOpen;
        public int Manual, Forced, Together, CaptureEarly, CaptureLast, TogetherEarly;
        public int MinTogetherPer10k = int.MaxValue, MaxTogetherPer10k;
        public Dictionary<string,int> Orders = new Dictionary<string,int>();
    }

    public static class Replay
    {
        static readonly string[] Features = { "match" };
        static readonly string[] Actions = NormalPlayRulesV2.Actions.Append(NormalPlayRulesV2.Capture).ToArray();
        static readonly NormalPlayAsset Mock = new NormalPlayAsset("mock", "mock.png", "line", "text");

        // The independent 7-D policy supplies the route. Reject the entire run on any divergence.
        public static (Stats, Detail) Measure(Balance reference, Style policy, bool matched, int count)
        {
            var stats = new Stats { Model="Rule2", Policy=policy.ToString(), Affinity=matched, Stamina=8, Limit=5 };
            var d = new Detail { Policy=stats.Policy, Affinity=matched, Samples=count };
            int blockTogether=0;
            for (int i=0; i<count; i++)
            {
                uint seed = unchecked((uint)i * 2654435761u);
                var expected = reference.Run(policy, seed, 8, 5, "TunedLimited");
                var game = new NormalPlaySessionV2(Features, matched ? Features : Array.Empty<string>(),
                    Actions, (a,r) => true, (a,r,n) => Mock, seed);
                bool available=false, drew=false, together=false;
                var order = new char[expected.Steps.Count];
                foreach (var e in expected.Steps)
                {
                    var before = game.State;
                    available |= game.Check(NormalPlayRulesV2.Capture) == ActionBlockV2.None;
                    if (before.RecoveryOnly) d.RecoveryMoves++;
                    if (!game.TryPlay(e.Action, before.Turns, out var t, out var reason, out var error))
                        throw new InvalidOperationException($"{policy} {seed} {reason} {error}");
                    var s = t.After;
                    var v = e.After;
                    if (t.ReactionId != e.Reaction || s.Seed != e.Seed || t.OpenRoll != e.OpenRoll ||
                        t.SpecialId != e.Special || s.Captured != v.Captured || s.Opened != v.Opened ||
                        s.Intimacy != v.Intimacy || s.Excitement != v.Excitement || s.Burden != v.Burden ||
                        s.Stamina != v.Stamina || s.Turns != e.Turn ||
                        t.SpecialCounts != (e.Special != "" && e.Reaction != "refuse"))
                        throw new InvalidOperationException($"{policy} {matched} {seed} turn {e.Turn}");
                    order[before.Turns] = v.Last;
                    d.Turns++;
                    if (t.OpenRoll.HasValue)
                    {
                        d.Draws++;
                        if (drew) d.RetryDraws++;
                        drew = true;
                    }
                    if (t.ActionId == NormalPlayRulesV2.Capture)
                    {
                        if (s.Turns == NormalPlayRulesV2.TurnLimit) d.CaptureLast++;
                        else d.CaptureEarly++;
                        if (before.Opened) d.CaptureAfterOpen++;
                        if (t.OpenRoll.HasValue) d.CaptureWithDraw++;
                    }
                    if (t.SpecialId != "" && !t.SpecialCounts) d.SpecialRefused++;
                    if (t.SpecialId == NormalPlayRulesV2.Together)
                    {
                        together=true;
                        d.Together++;
                        blockTogether++;
                        if (s.Turns < NormalPlayRulesV2.TurnLimit) d.TogetherEarly++;
                        if (!t.SpecialCounts) d.TogetherRefused++;
                    }
                }
                if (game.State.End == NormalPlayEndV2.None && !game.TryEnd(game.State.Turns))
                    throw new InvalidOperationException("Manual stop failed");
                var final = game.State;
                if (final.End.ToString() != expected.End)
                    throw new InvalidOperationException($"End {policy} {matched} {seed} {final.End} {expected.End}");
                var points = expected.Points;
                if (!game.TryScore(final.Turns, out var actual) || actual.End != final.End ||
                    actual.Base != points.Base || actual.Affinity != points.Affinity ||
                    actual.Reactions != points.Reactions || actual.Intimacy != points.Intimacy ||
                    actual.Excitement != points.Excitement || actual.Burden != points.Burden ||
                    actual.Special != points.Special || actual.Ending != points.Ending ||
                    actual.Raw != points.Raw || actual.Total != points.Total)
                    throw new InvalidOperationException($"Score {policy} {matched} {seed}: {actual?.Raw} vs {points.Raw}");
                if (available) d.CaptureAvailable++;
                if (final.Opened && final.Captured && !together) d.Separate++;
                if (final.End == NormalPlayEndV2.Stamina && final.Turns == 5) d.LastTurnExhausted++;
                if (final.End == NormalPlayEndV2.Manual) d.Manual++;
                if (final.End == NormalPlayEndV2.Down || final.End == NormalPlayEndV2.Burden ||
                    final.End == NormalPlayEndV2.Refusal) d.Forced++;
                var key = new string(order);
                d.Orders[key] = d.Orders.GetValueOrDefault(key)+1;
                // Reuse the trial score only after every state and the final reason match.
                stats.Add(expected);
                if ((i+1)%10000 == 0)
                {
                    d.MinTogetherPer10k = Math.Min(d.MinTogetherPer10k,blockTogether);
                    d.MaxTogetherPer10k = Math.Max(d.MaxTogetherPer10k,blockTogether);
                    blockTogether=0;
                }
            }
            if (d.CaptureEarly+d.CaptureLast != stats.Capture || d.Orders.Values.Sum() != count || d.Turns != stats.Turns ||
                d.Together != stats.Together || d.Together > d.CaptureWithDraw ||
                d.Separate+d.Together != stats.Capture+stats.Open-stats.AnySpecial ||
                d.Forced != stats.Down+stats.Refused+stats.Overload || d.Manual != stats.Manual)
                throw new InvalidOperationException("Inconsistent totals");
            stats.Finish();
            return (stats,d);
        }
    }
}

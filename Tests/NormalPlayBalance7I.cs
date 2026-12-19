using System;
using System.Linq;
using PromptMatrixGame.Rules;
using static PromptMatrixGame.Rules.NormalPlayRulesV2;

namespace Trial7I
{
    public sealed class Balance
    {
        public int Limit, Energy, Count, Turns, Moves, Switches, Special, Together;
        public int Down, Burden, Refusal, Stamina, EarlyStamina, Complete, Manual;
        public int RawPoints, RawMax, RawRevenue, FullRevenue, Points, Max, Revenue, Below40, From40, From60, From80;
        public bool Affinity;
        public string Policy, Mode;
        static readonly NormalPlayAsset Mock = new NormalPlayAsset("mock","mock.png","line","text");
        static readonly string[] Pair = { "A", "B" };

        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
        }

        string Choose(NormalPlaySessionV3 g)
        {
            var s = g.State;
            if (s.RecoveryOnly || s.Stamina < 2) return Match;
            switch (Policy)
            {
                case "Match": return Match;
                case "Intense": return Intense;
                case "Recover": return s.LastReaction == "confused" || s.Burden >= 40 ? Match : Intense;
                case "Cut": return Match;
                case "Special":
                    if (g.CheckAction(Capture) == ActionBlockV2.None) return Capture;
                    return g.ActionCount % 2 == 0 ? Intense : Match;
                default: throw new ArgumentException(Policy);
            }
        }

        bool WantsSwitch(NormalPlaySessionV3 g)
        {
            int used = g.State.Turns - g.ActionCount;
            switch (Mode)
            {
                case "None": return false;
                case "Once": return used == 0 && g.ActionCount >= 2;
                case "Twice": return used < 2 && g.ActionCount >= (used + 1) * 2;
                case "Max": return true;
                default: throw new ArgumentException(Mode);
            }
        }

        public static Balance Run(int limit, int energy, bool affinity, string policy, string mode, int count)
        {
            var row = new Balance { Limit=limit, Energy=energy, Affinity=affinity, Policy=policy, Mode=mode, Count=count };
            for (int i=0; i<count; i++)
            {
                var seed = unchecked((uint)i * 2654435761u);
                var g = new NormalPlaySessionV3(Pair,"A",affinity,seed,limit,energy,(id,a,r)=>true,(id,a,r,n)=>Mock);
                while (g.Phase != PlayPhaseV3.Finished)
                {
                    if (policy == "Cut" && g.ActionCount >= 2)
                    {
                        int? quote = g.ManualFeeEstimate;
                        Check(g.TryConfirmEnd(g.Cursor) && g.TryEnd(g.Cursor) && quote == g.Fee, "manual");
                        break;
                    }
                    var target = g.InteractionId == "A" ? "B" : "A";
                    if (row.WantsSwitch(g) && g.CheckSwitch(target) == SwitchBlock.None)
                    {
                        int? quote = g.ManualFeeEstimate;
                        Check(g.TryChoose(g.Cursor) && g.TrySwitch(g.Cursor,target) && g.TryRead(g.Cursor), "switch");
                        Check(quote == g.ManualFeeEstimate, "switch changed quote");
                    }
                    else
                    {
                        Check(g.TryPlay(g.Cursor,row.Choose(g)) == ActionBlockV2.None && g.TryRead(g.Cursor), "action");
                    }
                }
                if (limit == 5)
                {
                    // Check the comparison arm against the actual v2 session.
                    var features = new[] { "tea" };
                    var old = new NormalPlaySessionV2(features, affinity ? features : Array.Empty<string>(),
                        Actions.Append(Capture), (a,r)=>true, (a,r,n)=>Mock, seed);
                    foreach (var entry in g.History)
                    {
                        Check(old.TryPlay(entry.Action.ActionId,old.State.Turns,out var t,out _,out _) &&
                            t.After.Seed == entry.After.Seed && t.ReactionId == entry.Action.ReactionId, "legacy route");
                    }
                    if (g.State.End == NormalPlayEndV2.Manual) Check(old.TryEnd(g.ActionCount),"legacy manual");
                    Check(old.TryScore(g.ActionCount,out var score) && score.Total == g.Score.Total &&
                        score.End == g.Score.End && score.Fee == g.Fee, "legacy bill");
                }
                row.Record(g);
            }
            return row;
        }

        static int Value(string reaction)
        {
            switch (reaction)
            {
                case "normal": return 2;
                case "favorable": return 4;
                case "eager": return 5;
                case "confused": return -3;
                case "refuse": return -7;
                case "down": return -10;
                default: throw new ArgumentException(reaction);
            }
        }

        void Record(NormalPlaySessionV3 g)
        {
            var s = g.Score;
            Turns += s.Turns;
            Moves += g.ActionCount;
            Switches += s.Turns - g.ActionCount;
            if (s.Special != 0) Special++;
            if (s.Special == 18) Together++;
            Check(g.History.Count(e=>e.Action?.ActionId == Capture) <= 1 &&
                g.History.Count(e=>e.Action?.OpenSucceeded == true) <= 1 &&
                (s.Special == 0 || s.Special == 7 || s.Special == 14 || s.Special == 18), "special");
            switch (s.End)
            {
                case NormalPlayEndV2.Down: Down++; break;
                case NormalPlayEndV2.Burden: Burden++; break;
                case NormalPlayEndV2.Refusal: Refusal++; break;
                case NormalPlayEndV2.Stamina:
                    Stamina++;
                    if (s.Turns < Limit) EarlyStamina++;
                    break;
                case NormalPlayEndV2.TurnLimit: Complete++; break;
                case NormalPlayEndV2.Manual: Manual++; break;
                default: throw new InvalidOperationException();
            }
            int sum = g.History.Where(e=>e.Kind == EntryKindV3.Action).Sum(e=>Value(e.Action.ReactionId));
            int raw = s.Raw - s.Reactions + sum;
            int adjusted = raw - sum + sum * 5 / Limit;
            Check(s.Reactions == sum * 5 / Limit && s.BilledActions == g.ActionCount, "reaction scale");
            int before = Math.Max(0,Math.Min(100,raw));
            int after = Math.Max(0,Math.Min(100,adjusted));
            RawPoints += before;
            Points += after;
            if (before == 100) RawMax++;
            if (after == 100) Max++;
            if (after < 40) Below40++;
            else if (after < 60) From40++;
            else if (after < 80) From60++;
            else From80++;
            int fee = NormalPlayScoreV2.FeeBand(after);
            int original = NormalPlayScoreV2.FeeBand(before);
            if (s.End == NormalPlayEndV2.Manual)
            {
                fee = fee * g.ActionCount / Limit;
                original = original * g.ActionCount / Limit;
            }
            FullRevenue += fee;
            if (Limit > 5 && (s.End == NormalPlayEndV2.Refusal || s.End == NormalPlayEndV2.Burden || s.End == NormalPlayEndV2.Down))
                fee = fee * g.ActionCount / Limit;
            Check(after == s.Total && g.Fee == fee, "bill");
            Revenue += fee;
            RawRevenue += original;
        }
    }
}

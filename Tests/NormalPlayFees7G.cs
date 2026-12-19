using System;
using System.Linq;
using PromptMatrixGame.Rules;
using static PromptMatrixGame.Rules.NormalPlayRulesV2;

namespace Trial7G
{
    public sealed class Fees
    {
        public string Policy;
        public bool Affinity;
        public int Count, Turns, Points, Below40, From40, From60, From80, A, B, C, WishB;
        public int Refused, Manual, Exhausted, Recovery, Changed;
        public int None, Single, Separate, Together, NoneB, SingleB, SeparateB, TogetherB;

        static readonly string[] Features = { "A" };
        static readonly string[] Cells = Actions.Append(Capture).ToArray();
        static readonly NormalPlayAsset Mock = new NormalPlayAsset("mock","mock.png","line","text");

        // Reproduce 7-F decisions with the live session, then vary one decision at a time.
        string Choose(NormalPlaySessionV2 game)
        {
            var s = game.State;
            int i = s.Turns;
            if (Policy.StartsWith("Cut", StringComparison.Ordinal) && i == Policy[3] - '0') return null;
            if (s.RecoveryOnly) return Match;
            string intense = s.Stamina < 2 ? Match : Intense;
            switch (Policy)
            {
                case "Cut1": case "Cut2": case "Cut3": case "Cut4":
                case "Match": return Match;
                case "Direct": return Direct;
                case "Intense": return intense;
                case "Alternate": return i % 2 == 0 ? Match : intense;
                case "Delay":
                case "Recover":
                    if (s.LastReaction == "confused" || s.Burden >= 40) return Match;
                    if (Policy == "Delay" && s.LastAction == Match &&
                        s.RecoveryUsed && i >= 2 && game.History[i-2].ReactionId == "refuse")
                    {
                        Changed++;
                        return Match;
                    }
                    return intense;
                case "Special":
                    if ((i == 4 || s.Stamina <= 2) && game.Check(Capture) == ActionBlockV2.None) return Capture;
                    return i == 4 || i % 2 == 1 ? Match : intense;
                case "Stop":
                case "Adaptive":
                    if (s.Burden >= 50) return null;
                    if (Policy == "Stop" && s.Stamina <= 2)
                    {
                        Changed++;
                        return null;
                    }
                    if (s.LastReaction == "confused" || s.Burden >= 40) return Match;
                    if (game.Check(Capture) == ActionBlockV2.None) return Capture;
                    if (i >= 2 && s.LastAction == s.PriorAction && s.LastAction != Feint && s.Excitement < 80) return Feint;
                    if (s.Burden >= 30 || s.Stamina <= 5-i || s.Excitement >= 80) return Match;
                    return s.Intimacy < 30 && s.LastAction == Intense ? Match : intense;
                default: throw new ArgumentException(Policy);
            }
        }

        static int Band(int n) => n < 40 ? 400 : n < 60 ? 500 : n < 80 ? 600 : 700;

        public static Fees Run(string policy, bool affinity, int count)
        {
            var row = new Fees { Policy=policy, Affinity=affinity, Count=count };
            for (int i=0; i<count; i++)
            {
                var game = new NormalPlaySessionV2(Features, affinity ? Features : Array.Empty<string>(),
                    Cells, (a,r)=>true, (a,r,n)=>Mock, unchecked((uint)i * 2654435761u));
                while (game.State.End == NormalPlayEndV2.None)
                {
                    var action = row.Choose(game);
                    if (action == null)
                    {
                        if (!game.TryEnd(game.State.Turns)) throw new InvalidOperationException(policy);
                    }
                    else if (!game.TryPlay(action, game.State.Turns, out _, out var reason, out _))
                        throw new InvalidOperationException($"{policy} {i} {reason}");
                }
                var s = game.State;
                if (!game.TryScore(s.Turns,out var score)) throw new InvalidOperationException(policy);
                int n = score.Total, b = Band(n);
                row.Points += n;
                row.Turns += s.Turns;
                row.A += Math.Min(600,b);
                row.B += b;
                int c = s.End == NormalPlayEndV2.Manual ? b / 5 * s.Turns : b;
                if (score.BaseFee != b || score.Fee != c || !game.TryGetFee(s.Turns, out var fee) || fee != c)
                    throw new InvalidOperationException($"Fee {policy} {i}");
                row.C += fee;
                row.WishB += Band(score.Raw + (affinity ? 5 : 0));
                if (n < 40) row.Below40++;
                else if (n < 60) row.From40++;
                else if (n < 80) row.From60++;
                else row.From80++;
                if (s.End == NormalPlayEndV2.Refusal) row.Refused++;
                if (s.End == NormalPlayEndV2.Manual) row.Manual++;
                if (s.End == NormalPlayEndV2.Stamina) row.Exhausted++;
                if (s.RecoveryUsed) row.Recovery++;
                switch (score.Special)
                {
                    case 0: row.None++; row.NoneB+=b; break;
                    case 7: row.Single++; row.SingleB+=b; break;
                    case 14: row.Separate++; row.SeparateB+=b; break;
                    case 18: row.Together++; row.TogetherB+=b; break;
                    default: throw new InvalidOperationException("Special");
                }
            }
            return row;
        }
    }
}

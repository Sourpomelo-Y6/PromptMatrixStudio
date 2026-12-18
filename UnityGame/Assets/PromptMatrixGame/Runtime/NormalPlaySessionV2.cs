using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    public enum NormalPlayEndV2 { None, Down, Burden, Refusal, Stamina, TurnLimit, Manual, Cancelled }
    public enum ActionBlockV2 { None, Ended, Unknown, MissingCells, RecoveryOnly, Stamina, Stale, Busy, AssetFailure }
    public enum FeintTiming { None, Unprepared, Prepared, Blocked, Repeated }

    // Immutable snapshots allow a host to discard a failed attempt without rolling back the RNG.
    public sealed class NormalPlayStateV2
    {
        public bool Matches { get; }
        public uint Seed { get; }
        public int Turns { get; }
        public int Stamina { get; }
        public int Intimacy { get; }
        public int Excitement { get; }
        public int Burden { get; }
        public string LastAction { get; }
        public string PriorAction { get; }
        public string LastReaction { get; }
        public bool RecoveryUsed { get; }
        public bool RecoveryOnly => End == NormalPlayEndV2.None && LastReaction == "refuse";
        public NormalPlayEndV2 End { get; }

        internal NormalPlayStateV2(bool matches, uint seed, int turns, int stamina, int intimacy,
            int excitement, int burden, string last, string prior, string reaction, bool recoveryUsed, NormalPlayEndV2 end)
        {
            Matches = matches;
            Seed = seed;
            Turns = turns;
            Stamina = stamina;
            Intimacy = intimacy;
            Excitement = excitement;
            Burden = burden;
            LastAction = last;
            PriorAction = prior;
            LastReaction = reaction;
            RecoveryUsed = recoveryUsed;
            End = end;
        }

        internal NormalPlayStateV2 Finish() => new NormalPlayStateV2(Matches, Seed, Turns, Stamina,
            Intimacy, Excitement, Burden, LastAction, PriorAction, LastReaction, RecoveryUsed,
            Turns == 0 ? NormalPlayEndV2.Cancelled : NormalPlayEndV2.Manual);
    }

    public sealed class NormalPlayTurnV2
    {
        public NormalPlayStateV2 Before { get; }
        public NormalPlayStateV2 After { get; }
        public string ActionId => After.LastAction;
        public string ReactionId => After.LastReaction;
        public int StaminaDelta => After.Stamina - Before.Stamina;
        public int IntimacyDelta => After.Intimacy - Before.Intimacy;
        public int ExcitementDelta => After.Excitement - Before.Excitement;
        public int BurdenDelta => After.Burden - Before.Burden;
        public IReadOnlyList<int> Weights { get; }
        public int Roll { get; }
        public NormalPlayAsset Asset { get; }

        internal NormalPlayTurnV2(NormalPlayStateV2 before, NormalPlayStateV2 after,
            IReadOnlyList<int> weights, int roll, NormalPlayAsset asset)
        {
            Before = before;
            After = after;
            Weights = weights;
            Roll = roll;
            Asset = asset;
        }
    }

    public static class NormalPlayRulesV2
    {
        public const int Version = 2, DefaultStamina = 8, TurnLimit = 5;
        public const uint DefaultSeed = 1077;
        public const string Direct = "move_directly", Match = "match_partner",
            Intense = "move_intensely", Feint = "feint_stop";
        public static readonly IReadOnlyList<string> Actions = Array.AsReadOnly(new[] { Direct, Match, Intense, Feint });
        public static readonly IReadOnlyList<string> Reactions = Array.AsReadOnly(
            new[] { "normal", "favorable", "eager", "confused", "refuse", "down" });

        public static NormalPlayStateV2 Start(bool matches, uint seed = DefaultSeed) =>
            new NormalPlayStateV2(matches, seed, 0, DefaultStamina, 0, 0, 0, null, null, null, false, NormalPlayEndV2.None);

        public static int StaminaCost(string action)
        {
            if (!Actions.Contains(action)) throw new ArgumentException("未対応の行動です。", nameof(action));
            return action == Intense ? 2 : 1;
        }

        public static ActionBlockV2 Check(NormalPlayStateV2 state, string action)
        {
            if (state.End != NormalPlayEndV2.None) return ActionBlockV2.Ended;
            if (!Actions.Contains(action)) return ActionBlockV2.Unknown;
            if (state.RecoveryOnly && action != Match) return ActionBlockV2.RecoveryOnly;
            return state.Stamina < StaminaCost(action) ? ActionBlockV2.Stamina : ActionBlockV2.None;
        }

        public static bool DiminishingMatch(NormalPlayStateV2 s) =>
            s.LastAction == Match && s.PriorAction == Match && s.Burden < 20 &&
            s.LastReaction != "confused" && s.LastReaction != "refuse";

        public static FeintTiming FeintStatus(NormalPlayStateV2 s)
        {
            if (s.LastAction == Feint) return FeintTiming.Repeated;
            if (s.LastAction == null || s.LastAction != s.PriorAction) return FeintTiming.Unprepared;
            return s.Burden < 40 && (s.LastReaction == "normal" || s.LastReaction == "favorable" ||
                s.LastReaction == "eager") ? FeintTiming.Prepared : FeintTiming.Blocked;
        }

        private static int Clamp(int n) => Math.Max(0, Math.Min(100, n));

        public static IReadOnlyList<int> Weights(NormalPlayStateV2 s, string action)
        {
            // Indices follow Reactions, independent of the package's display order.
            int[] w;
            switch (action)
            {
                case Direct: w = new[] { 55, 15, 10, 18, 2, 0 }; break;
                case Match: w = new[] { 55, 25, 5, 14, 1, 0 }; break;
                case Intense: w = new[] { 35, 5, 25, 30, 5, 0 }; break;
                case Feint: w = new[] { 45, 10, 15, 26, 4, 0 }; break;
                default: throw new ArgumentException("未対応の行動です。", nameof(action));
            }
            if (s.Matches) { w[1] += 10; w[3] -= 5; }
            if (s.Intimacy >= 40) w[1] += 15;
            if (s.Excitement >= 50) w[2] += 15;
            if (s.Stamina <= 2) { w[3] += 10; w[4] += 5; }
            if (s.Burden >= 40) { w[3] += 15; w[4] += 10; }
            if (s.Burden >= 70) { w[4] += 20; w[5] += 15; }
            if (s.LastReaction == "confused" && action == Match) { w[1] += 15; w[3] -= 10; }
            if (action == Feint)
            {
                switch (FeintStatus(s))
                {
                    case FeintTiming.Repeated: w[2] -= 10; w[3] += 20; w[4] += 10; break;
                    case FeintTiming.Prepared: w[2] += 40; w[3] -= 15; break;
                }
            }
            for (int i = 0; i < w.Length; i++) w[i] = Clamp(w[i]);
            return Array.AsReadOnly(w);
        }

        public static string SelectReaction(IReadOnlyList<int> weights, int roll)
        {
            if (weights == null || weights.Count != Reactions.Count || weights.Any(w => w < 0 || w > 100) ||
                weights.Sum() == 0) throw new InvalidDataException("反応の重みが不正です。");
            if (roll < 0) throw new ArgumentOutOfRangeException(nameof(roll));
            for (int i = 0; i < Reactions.Count; i++)
            {
                roll -= weights[i];
                if (roll < 0) return Reactions[i];
            }
            throw new ArgumentOutOfRangeException(nameof(roll));
        }

        // One ordinary draw only. Special effects and their RNG are reserved for 7-F.
        public static NormalPlayTurnV2 Preview(NormalPlayStateV2 s, string action)
        {
            var block = Check(s, action);
            if (block != ActionBlockV2.None) throw new InvalidOperationException(block.ToString());
            var weights = Weights(s, action);
            uint seed = unchecked(1664525u * s.Seed + 1013904223u);
            int roll = (int)(((ulong)seed * (uint)weights.Sum()) >> 32);
            var reaction = SelectReaction(weights, roll);
            return new NormalPlayTurnV2(s, Advance(s, action, reaction, seed), weights, roll, null);
        }

        internal static NormalPlayStateV2 Advance(NormalPlayStateV2 s, string action, string reaction, uint seed)
        {
            int intimacy = s.Intimacy, excitement = s.Excitement, burden = s.Burden;
            switch (action)
            {
                case Direct: intimacy += 10; excitement += 15; burden += 5; break;
                case Match: intimacy += DiminishingMatch(s) ? 5 : 20; excitement += 5; burden -= 15; break;
                case Intense: intimacy += 5; excitement += 30; burden += 15; break;
                case Feint: intimacy += 5; excitement += 15; burden += 5; break;
                default: throw new ArgumentException(nameof(action));
            }
            switch (reaction)
            {
                case "normal": break;
                case "favorable": intimacy += 10; burden -= 5; break;
                case "eager": excitement += 15; break;
                case "confused": intimacy -= 5; excitement -= 5; burden += 10; break;
                case "refuse": intimacy -= 10; excitement -= 15; burden += 20; break;
                case "down": excitement -= 30; burden += 30; break;
                default: throw new ArgumentException(nameof(reaction));
            }
            burden = Clamp(burden);
            int stamina = s.Stamina - StaminaCost(action);
            int turns = s.Turns + 1;
            bool recover = reaction == "refuse" && !s.RecoveryUsed && burden < 40;
            var end = reaction == "down" ? NormalPlayEndV2.Down :
                burden == 100 ? NormalPlayEndV2.Burden :
                reaction == "refuse" && !recover ? NormalPlayEndV2.Refusal :
                stamina == 0 ? NormalPlayEndV2.Stamina :
                turns == TurnLimit ? NormalPlayEndV2.TurnLimit : NormalPlayEndV2.None;
            return new NormalPlayStateV2(s.Matches, seed, turns, stamina, Clamp(intimacy), Clamp(excitement),
                burden, action, s.LastAction, reaction, s.RecoveryUsed || recover, end);
        }
    }

    public sealed class NormalPlaySessionV2
    {
        private readonly List<NormalPlayTurnV2> history = new List<NormalPlayTurnV2>();
        private readonly Func<string, string, int, NormalPlayAsset> loadAsset;
        private bool resolving;
        public NormalPlayStateV2 State { get; private set; }
        public IReadOnlyList<NormalPlayTurnV2> History { get; }
        public IReadOnlyList<string> AvailableActions { get; }

        public NormalPlaySessionV2(IEnumerable<string> employeeFeatures, IEnumerable<string> customerPreferences,
            IEnumerable<string> declaredActions, Func<string, string, bool> hasCell,
            Func<string, string, int, NormalPlayAsset> loadAsset, uint seed = NormalPlayRulesV2.DefaultSeed)
        {
            this.loadAsset = loadAsset ?? throw new ArgumentNullException(nameof(loadAsset));
            if (hasCell == null) throw new ArgumentNullException(nameof(hasCell));
            State = NormalPlayRulesV2.Start(employeeFeatures.Intersect(customerPreferences, StringComparer.Ordinal).Any(), seed);
            History = history.AsReadOnly();
            var declared = new HashSet<string>(declaredActions, StringComparer.Ordinal);
            AvailableActions = Array.AsReadOnly(NormalPlayRulesV2.Actions.Where(a =>
                declared.Contains(a) && NormalPlayRulesV2.Reactions.All(r => hasCell(a, r))).ToArray());
            if (AvailableActions.Count == 0) throw new InvalidDataException("6反応の素材が揃った行動がありません。");
        }

        public ActionBlockV2 Check(string action)
        {
            if (resolving) return ActionBlockV2.Busy;
            var reason = NormalPlayRulesV2.Check(State, action);
            if (reason != ActionBlockV2.None) return reason;
            return AvailableActions.Contains(action) ? ActionBlockV2.None : ActionBlockV2.MissingCells;
        }

        public bool TryPlay(string action, int expectedTurns, out NormalPlayTurnV2 turn,
            out ActionBlockV2 reason, out string error)
        {
            turn = null;
            error = null;
            reason = expectedTurns != State.Turns ? ActionBlockV2.Stale : Check(action);
            if (reason != ActionBlockV2.None) return false;
            resolving = true;
            try
            {
                var attempt = NormalPlayRulesV2.Preview(State, action);
                var visits = history.Count(t => t.ActionId == action && t.ReactionId == attempt.ReactionId);
                var asset = loadAsset(action, attempt.ReactionId, visits)
                    ?? throw new InvalidDataException("採用素材がありません。");
                turn = new NormalPlayTurnV2(State, attempt.After, attempt.Weights, attempt.Roll, asset);
                history.Add(turn);
                State = turn.After;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                reason = ActionBlockV2.AssetFailure;
                error = ex.Message;
                return false;
            }
            finally { resolving = false; }
        }

        public bool TryEnd(int expectedTurns)
        {
            if (resolving || State.End != NormalPlayEndV2.None || expectedTurns != State.Turns) return false;
            State = State.Finish();
            return true;
        }
    }
}

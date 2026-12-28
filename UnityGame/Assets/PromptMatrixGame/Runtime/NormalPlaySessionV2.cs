using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    public enum NormalPlayEndV2 { None, Down, Burden, Refusal, Stamina, TurnLimit, Manual, Cancelled }
    public enum ActionBlockV2 { None, Ended, Unknown, MissingCells, RecoveryOnly, Stamina, Stale, Busy, AssetFailure, CaptureUsed, LowExcitement, HighBurden }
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
        public bool Captured { get; }
        public bool Opened { get; }
        public bool RecoveryUsed { get; }
        public bool RecoveryOnly => End == NormalPlayEndV2.None && LastReaction == "refuse";
        public NormalPlayEndV2 End { get; }

        internal NormalPlayStateV2(bool matches, uint seed, int turns, int stamina, int intimacy,
            int excitement, int burden, string last, string prior, string reaction, bool recoveryUsed, NormalPlayEndV2 end,
            bool captured = false, bool opened = false)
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
            Captured = captured;
            Opened = opened;
            End = end;
        }

        internal NormalPlayStateV2 Finish() => new NormalPlayStateV2(Matches, Seed, Turns, Stamina,
            Intimacy, Excitement, Burden, LastAction, PriorAction, LastReaction, RecoveryUsed,
            Turns == 0 ? NormalPlayEndV2.Cancelled : NormalPlayEndV2.Manual, Captured, Opened);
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
        public uint ReactionSeed { get; }
        public int? OpenRoll { get; }
        public bool OpenSucceeded => OpenRoll < 50;
        public string SpecialId => ActionId == NormalPlayRulesV2.Capture
            ? (OpenSucceeded ? NormalPlayRulesV2.Together : NormalPlayRulesV2.Capture)
            : (OpenSucceeded ? NormalPlayRulesV2.Open : "");
        public bool SpecialCounts => SpecialId.Length != 0 && ReactionId != "refuse";
        public string AssetActionId { get; }
        public int AssetVisit { get; }
        public NormalPlayAsset Asset { get; }

        internal NormalPlayTurnV2(NormalPlayStateV2 before, NormalPlayStateV2 after,
            IReadOnlyList<int> weights, int roll, uint reactionSeed, int? openRoll,
            NormalPlayAsset asset = null, string assetActionId = null, int assetVisit = 0)
        {
            Before = before;
            After = after;
            Weights = weights;
            Roll = roll;
            ReactionSeed = reactionSeed;
            OpenRoll = openRoll;
            AssetActionId = assetActionId;
            AssetVisit = assetVisit;
            Asset = asset;
        }
    }

    public static class NormalPlayRulesV2
    {
        public const int Version = 2, DefaultStamina = 8, TurnLimit = 5;
        public const uint DefaultSeed = 1077;
        public const string Direct = "move_directly", Match = "match_partner",
            Intense = "move_intensely", Feint = "feint_stop",
            Capture = "capture_heart", Open = "open_heart", Together = "capture_and_open";
        public static readonly IReadOnlyList<string> Actions = Array.AsReadOnly(new[] { Direct, Match, Intense, Feint });
        public static readonly IReadOnlyList<string> Reactions = Array.AsReadOnly(
            new[] { "normal", "favorable", "eager", "confused", "refuse", "down" });

        public static NormalPlayStateV2 Start(bool matches, uint seed = DefaultSeed) =>
            new NormalPlayStateV2(matches, seed, 0, DefaultStamina, 0, 0, 0, null, null, null, false, NormalPlayEndV2.None);

        public static int StaminaCost(string action)
        {
            if (action != Capture && !Actions.Contains(action)) throw new ArgumentException("未対応の行動です。", nameof(action));
            return action == Intense || action == Capture ? 2 : 1;
        }

        public static ActionBlockV2 Check(NormalPlayStateV2 state, string action)
        {
            if (state.End != NormalPlayEndV2.None) return ActionBlockV2.Ended;
            if (action != Capture && !Actions.Contains(action)) return ActionBlockV2.Unknown;
            if (state.RecoveryOnly && action != Match) return ActionBlockV2.RecoveryOnly;
            if (action == Capture)
            {
                if (state.Captured) return ActionBlockV2.CaptureUsed;
                if (state.Excitement < 80) return ActionBlockV2.LowExcitement;
                if (state.Burden > 40) return ActionBlockV2.HighBurden;
            }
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
                case Capture:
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

        private static uint NextSeed(uint seed) => unchecked(1664525u * seed + 1013904223u);
        private static int Draw(uint seed, int range) => (int)(((ulong)seed * (uint)range) >> 32);

        public static NormalPlayTurnV2 Preview(NormalPlayStateV2 s, string action, bool enableSpecials = true) =>
            PreviewWithLimit(s, action, enableSpecials, TurnLimit);

        internal static NormalPlayTurnV2 PreviewWithLimit(NormalPlayStateV2 s, string action, bool enableSpecials, int limit)
        {
            var block = !enableSpecials && action == Capture ? ActionBlockV2.Unknown : Check(s, action);
            if (block != ActionBlockV2.None) throw new InvalidOperationException(block.ToString());
            var weights = Weights(s, action);
            return DrawTurn(s, action, enableSpecials, limit, weights);
        }

        // Caller validates the action before calculating its final reaction weights.
        internal static NormalPlayTurnV2 DrawTurn(NormalPlayStateV2 s, string action, bool enableSpecials,
            int limit, IReadOnlyList<int> weights)
        {
            uint seed = NextSeed(s.Seed);
            int roll = Draw(seed, weights.Sum());
            var reaction = SelectReaction(weights, roll);
            var after = AdvanceWithLimit(s, action, reaction, seed, enableSpecials, limit, out var openRoll);
            return new NormalPlayTurnV2(s, after, weights, roll, seed, openRoll);
        }

        internal static NormalPlayStateV2 Advance(NormalPlayStateV2 s, string action, string reaction, uint seed,
            bool enableSpecials, out int? openRoll) =>
            AdvanceWithLimit(s, action, reaction, seed, enableSpecials, TurnLimit, out openRoll);

        private static NormalPlayStateV2 AdvanceWithLimit(NormalPlayStateV2 s, string action, string reaction,
            uint seed, bool enableSpecials, int limit, out int? openRoll)
        {
            int intimacy = s.Intimacy, excitement = s.Excitement, burden = s.Burden;
            switch (action)
            {
                case Capture: break;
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
            openRoll = null;
            if (enableSpecials && !s.Opened && reaction != "down" && intimacy >= 65 && burden <= 30)
            {
                seed = NextSeed(seed);
                openRoll = Draw(seed, 100);
            }
            bool recover = reaction == "refuse" && !s.RecoveryUsed && burden < 40;
            var end = reaction == "down" ? NormalPlayEndV2.Down :
                burden == 100 ? NormalPlayEndV2.Burden :
                reaction == "refuse" && !recover ? NormalPlayEndV2.Refusal :
                stamina == 0 ? NormalPlayEndV2.Stamina :
                turns == limit ? NormalPlayEndV2.TurnLimit : NormalPlayEndV2.None;
            return new NormalPlayStateV2(s.Matches, seed, turns, stamina, Clamp(intimacy), Clamp(excitement),
                burden, action, s.LastAction, reaction, s.RecoveryUsed || recover, end,
                s.Captured || action == Capture, s.Opened || openRoll < 50);
        }
    }

    // Signed components. Only the final sum is bounded.
    public sealed class NormalPlayScoreV2
    {
        public int Base => 40;
        public int Affinity { get; }
        public int Reactions { get; }
        public int Intimacy { get; }
        public int Excitement { get; }
        public int Burden { get; }
        public int Special { get; }
        private readonly string firstSpecial, secondSpecial, excludedSpecial;

        public static string SpecialName(string id) => id switch
        {
            NormalPlayRulesV2.Capture => "心をつかむ",
            NormalPlayRulesV2.Open => "心を開く",
            NormalPlayRulesV2.Together => "同時発動",
            _ => ""
        };

        public string SpecialDetail
        {
            get
            {
                var text = firstSpecial == null ? "" : SpecialName(firstSpecial);
                if (secondSpecial != null) text += "・" + SpecialName(secondSpecial) + "（別手）";
                if (firstSpecial != null) text += $" +{Special}";
                if (excludedSpecial != null)
                    text += (text.Length == 0 ? "" : "\n") + SpecialName(excludedSpecial) + "（拒否・評価対象外）";
                return text.Length == 0 ? "特殊なし 0" : text;
            }
        }

        public string Breakdown =>
            $"基本 {Base}　相性 {Affinity:+0;−0;0}　反応 {Reactions:+0;−0;0}\n" +
            $"親密 {Intimacy:+0;−0;0}　高揚 {Excitement:+0;−0;0}　負担 {Burden:+0;−0;0}\n" +
            $"終了 {Ending:+0;−0;0}";

        public string FeeDetail => $"{FeeRange(Total)}の基本料金 {BaseFee}円" +
            (IsProrated ? $" × {BilledActions}/{limit}手分" : "");
        public int Ending { get; }
        public NormalPlayEndV2 End { get; }
        public int Raw => Base + Affinity + Reactions + Intimacy + Excitement + Burden + Special + Ending;
        public int Total => Math.Max(0, Math.Min(100, Raw));

        public int Turns { get; }
        public int BaseFee => FeeBand(Total);
        private readonly int limit;
        public int BilledActions { get; }
        public bool IsProrated => End == NormalPlayEndV2.Manual ||
            (limit > NormalPlayRulesV2.TurnLimit && (End == NormalPlayEndV2.Down ||
                End == NormalPlayEndV2.Burden || End == NormalPlayEndV2.Refusal));
        public int Fee => IsProrated ? BaseFee * BilledActions / limit : BaseFee;

        public static int FeeBand(int satisfaction)
        {
            if (satisfaction < 0 || satisfaction > 100) throw new ArgumentOutOfRangeException(nameof(satisfaction));
            return satisfaction < 40 ? 400 : satisfaction < 60 ? 500 : satisfaction < 80 ? 600 : 700;
        }

        public static string FeeRange(int satisfaction) => FeeBand(satisfaction) switch
        {
            400 => "0～39点",
            500 => "40～59点",
            600 => "60～79点",
            700 => "80～100点",
            _ => throw new InvalidOperationException("料金帯が未定義です。")
        };

        internal NormalPlayScoreV2(NormalPlayStateV2 state, IReadOnlyList<NormalPlayTurnV2> history)
            : this(state, history, NormalPlayRulesV2.TurnLimit, state.Turns) { }

        internal NormalPlayScoreV2(NormalPlayStateV2 state, IReadOnlyList<NormalPlayTurnV2> history,
            int turnLimit, int billedActions, int? affinityPoints = null)
        {
            limit = turnLimit;
            BilledActions = billedActions;
            End = state.End;
            Turns = state.Turns;
            Affinity = affinityPoints ?? (state.Matches ? 5 : 0);
            Intimacy = state.Intimacy / 10;
            Excitement = state.Excitement / 10;
            Burden = -(state.Burden / 5);
            foreach (var turn in history)
            {
                Reactions += ReactionPoints(turn.ReactionId);
                if (turn.SpecialCounts)
                {
                    if (firstSpecial == null) firstSpecial = turn.SpecialId;
                    else secondSpecial = turn.SpecialId;
                    Special += turn.SpecialId == NormalPlayRulesV2.Together ? 18 : 7;
                }
                else if (turn.SpecialId.Length != 0) excludedSpecial = turn.SpecialId;
            }

            // Scale the signed sum once. Switching cannot change the denominator.
            Reactions = Reactions * NormalPlayRulesV2.TurnLimit / limit;
            var last = history[history.Count - 1];
            switch (End)
            {
                case NormalPlayEndV2.Down: Ending = -20; break;
                case NormalPlayEndV2.Burden: Ending = -15; break;
                case NormalPlayEndV2.Refusal: Ending = -12; break;
                case NormalPlayEndV2.Stamina:
                    Ending = last.SpecialCounts && last.SpecialId == NormalPlayRulesV2.Together ? -2
                        : state.Turns == limit ? -3 : -8;
                    break;
                case NormalPlayEndV2.TurnLimit: Ending = 0; break;
                case NormalPlayEndV2.Manual:
                    Ending = -10 + Math.Min(40, Math.Max(0, state.Burden - 30)) / 4;
                    break;
                default: throw new InvalidOperationException("採点対象外の終了理由です。");
            }
        }

        private static int ReactionPoints(string reaction)
        {
            switch (reaction)
            {
                case "normal": return 2;
                case "favorable": return 4;
                case "eager": return 5;
                case "confused": return -3;
                case "refuse": return -7;
                case "down": return -10;
                default: throw new ArgumentException(nameof(reaction));
            }
        }
    }

    public sealed class NormalPlaySessionV2
    {
        private readonly List<NormalPlayTurnV2> history = new List<NormalPlayTurnV2>();
        private readonly Func<string, string, int, NormalPlayAsset> loadAsset;
        private readonly HashSet<string> declared;
        private readonly Func<string, string, bool> hasCell;
        private readonly bool enableSpecials;
        public bool HasCaptureCells { get; }
        private bool resolving;
        private NormalPlayScoreV2 finalScore;
        private int? manualQuote;
        public NormalPlayStateV2 State { get; private set; }
        public IReadOnlyList<NormalPlayTurnV2> History { get; }
        public IReadOnlyList<string> AvailableActions { get; }

        public NormalPlaySessionV2(IEnumerable<string> employeeFeatures, IEnumerable<string> customerPreferences,
            IEnumerable<string> declaredActions, Func<string, string, bool> hasCell,
            Func<string, string, int, NormalPlayAsset> loadAsset, uint seed = NormalPlayRulesV2.DefaultSeed,
            bool enableSpecials = true)
        {
            this.loadAsset = loadAsset ?? throw new ArgumentNullException(nameof(loadAsset));
            if (hasCell == null) throw new ArgumentNullException(nameof(hasCell));
            State = NormalPlayRulesV2.Start(employeeFeatures.Intersect(customerPreferences, StringComparer.Ordinal).Any(), seed);
            History = history.AsReadOnly();
            this.hasCell = hasCell;
            declared = new HashSet<string>(declaredActions, StringComparer.Ordinal);
            this.enableSpecials = enableSpecials;
            HasCaptureCells = enableSpecials && declared.Contains(NormalPlayRulesV2.Capture) &&
                NormalPlayRulesV2.Reactions.All(r => hasCell(NormalPlayRulesV2.Capture, r));
            AvailableActions = Array.AsReadOnly(NormalPlayRulesV2.Actions.Where(a =>
                declared.Contains(a) && NormalPlayRulesV2.Reactions.All(r => hasCell(a, r))).ToArray());
            if (AvailableActions.Count == 0) throw new InvalidDataException("6反応の素材が揃った行動がありません。");
        }

        public ActionBlockV2 Check(string action)
        {
            if (resolving) return ActionBlockV2.Busy;
            if (!enableSpecials && action == NormalPlayRulesV2.Capture) return ActionBlockV2.Unknown;
            var reason = NormalPlayRulesV2.Check(State, action);
            if (reason != ActionBlockV2.None) return reason;
            if (action == NormalPlayRulesV2.Capture) return HasCaptureCells ? ActionBlockV2.None : ActionBlockV2.MissingCells;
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
                var attempt = NormalPlayRulesV2.Preview(State, action, enableSpecials);
                // Select one cell for all tracks. A failed read must never trigger a fallback.
                var cell = action;
                if (attempt.SpecialCounts && attempt.OpenSucceeded && declared.Contains(attempt.SpecialId)
                    && hasCell(attempt.SpecialId, attempt.ReactionId))
                    cell = attempt.SpecialId;
                var visits = history.Count(t => t.AssetActionId == cell && t.ReactionId == attempt.ReactionId);
                var asset = loadAsset(cell, attempt.ReactionId, visits)
                    ?? throw new InvalidDataException("採用素材がありません。");
                turn = new NormalPlayTurnV2(State, attempt.After, attempt.Weights, attempt.Roll,
                    attempt.ReactionSeed, attempt.OpenRoll, asset, cell, visits);
                history.Add(turn);
                State = turn.After;
                manualQuote = null;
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

        // A quote never changes the active state or consumes a draw.
        public int? ManualFeeEstimate => resolving || State.End != NormalPlayEndV2.None ? (int?)null :
            State.Turns == 0 ? 0 : (manualQuote ??= new NormalPlayScoreV2(State.Finish(), History).Fee);

        // The host owns result pagination. Pass the count of fully acknowledged turns.
        public bool TryScore(int readTurns, out NormalPlayScoreV2 score)
        {
            score = null;
            if (resolving || State.End == NormalPlayEndV2.None || State.End == NormalPlayEndV2.Cancelled ||
                readTurns != State.Turns) return false;
            score = finalScore ??= new NormalPlayScoreV2(State, History);
            return true;
        }

        // A confirmed zero-turn cancellation has a fee but no satisfaction score.
        public bool TryGetFee(int readTurns, out int fee)
        {
            fee = 0;
            if (State.End == NormalPlayEndV2.Cancelled) return readTurns == 0;
            if (!TryScore(readTurns, out var score)) return false;
            fee = score.Fee;
            return true;
        }

        public bool TryEnd(int expectedTurns)
        {
            if (resolving || State.End != NormalPlayEndV2.None || expectedTurns != State.Turns) return false;
            State = State.Finish();
            return true;
        }
    }
}

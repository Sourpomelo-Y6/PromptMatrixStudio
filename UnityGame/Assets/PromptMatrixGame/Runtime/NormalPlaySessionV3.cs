using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    public enum PlayPhaseV3 { Ready, ChoosingInteraction, ConfirmingEnd, Unread, Finished, ReloadRequired }
    public enum SwitchBlock { None, Busy, FirstAction, RecoveryOnly, Consecutive, LastTurn, Unknown, Same, MissingCells, Stamina }
    public enum EntryKindV3 { Action, Switch }

    public static class PersonalityContract
    {
        public const int Schema = 5, Version = 1;
        public static string Error(bool employee, string personality, string style, string skill)
        {
            if (!employee)
                return string.IsNullOrEmpty(personality) && string.IsNullOrEmpty(style) && string.IsNullOrEmpty(skill)
                    ? null : "スタッフ以外に個性が指定されています。";
            switch (personality)
            {
                case "standard": case "bright": case "quiet": case "diligent":
                case "friendly": case "cool": case "whimsical": break;
                default: return "性格 personality_id が未指定または不正です。";
            }
            if (style != "standard" && style != "early" && style != "late")
                return "反応傾向 reaction_style_id が未指定または不正です。";
            switch (skill)
            {
                case "none": case "start": case "focus": case "welcome": case "comfort": case "backup": return null;
                default: return "固有能力 skill_id が未指定または不正です。";
            }
        }
    }

    // Stable, ID-sorted data independent of the current shift and the editable package.
    internal sealed class PersonalityRoster
    {
        private readonly Dictionary<string, ServicePersonality> staff = new Dictionary<string, ServicePersonality>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> personalities = new Dictionary<string, string>(StringComparer.Ordinal);
        internal string PersonalityOf(string employee) => personalities[employee];
        private readonly byte[] definition;
        private readonly List<(int End, string Label)> fields = new List<(int, string)>();
        internal const string Mismatch = "個性設定または個性規則版が保存時と異なります。開始時の素材を選択してください。";

        internal PersonalityRoster(IEnumerable<(string Id, string Personality, string Style, string Skill)> profiles)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            var ordered = profiles.OrderBy(p => p.Id, StringComparer.Ordinal).ToArray();
            if (ordered.Length == 0) throw new InvalidDataException("個性設定にスタッフがいません。");
            w.Write(PersonalityContract.Version);
            w.Write(ordered.Length);
            fields.Add(((int)stream.Position, "規則版・人数"));
            void Field(string value, string label)
            {
                w.Write(value);
                fields.Add(((int)stream.Position, label));
            }
            foreach (var p in ordered)
            {
                string error = PersonalityContract.Error(true, p.Personality, p.Style, p.Skill);
                if (string.IsNullOrWhiteSpace(p.Id) || staff.ContainsKey(p.Id) || error != null)
                    throw new InvalidDataException(p.Id + " " + (error ?? "個性設定のスタッフIDが不正です。"));
                personalities.Add(p.Id, p.Personality);
                staff.Add(p.Id, new ServicePersonality(p.Style, p.Skill));
                Field(p.Id, "スタッフID");
                Field(p.Personality, p.Id + " の性格");
                Field(p.Style, p.Id + " の反応傾向");
                Field(p.Skill, p.Id + " の固有能力");
            }
            definition = stream.ToArray();
        }

        internal ServicePersonality For(string employee) => staff.TryGetValue(employee, out var value)
            ? value : throw new InvalidDataException(employee + " の個性設定がありません。");
        internal void Write(BinaryWriter w) => w.Write(definition);
        internal string Encoded => Convert.ToBase64String(definition);

        internal void Verify(BinaryReader r)
        {
            // Never allocate strings from untrusted lengths.
            var data = r.ReadBytes(definition.Length);
            for (int i = 0; i < definition.Length; i++)
                if (i >= data.Length || data[i] != definition[i])
                    throw new InvalidDataException(fields.First(f => f.End > i).Label + "が一致しません。" + Mismatch);
        }
    }

    // Derived from committed actions only. A switch counts as a turn, never as a reaction.
    public sealed class PersonalityEffect
    {
        public IReadOnlyList<int> Original { get; }
        public IReadOnlyList<int> Weights { get; }
        public int StyleDelta { get; }
        public string ActivatedSkill { get; }
        public int SkillDelta { get; }
        public int Transfer => Original[0] - Weights[0];
        public bool SkillApplied => SkillDelta != 0 && Transfer != Allowed(Original, StyleDelta);

        private static int Allowed(IReadOnlyList<int> w, int delta)
        {
            if (delta == 0 || w[0] == 0 || w[1] == 0) return 0;
            int from = delta > 0 ? 0 : 1;
            int amount = Math.Min(8, Math.Min(Math.Abs(delta), Math.Min(w[from] - 1, 100 - w[1 - from])));
            return Math.Sign(delta) * amount;
        }

        internal PersonalityEffect(IReadOnlyList<int> weights, int style, string skill, int bonus)
        {
            Original = weights;
            StyleDelta = style;
            ActivatedSkill = bonus == 0 ? null : skill;
            SkillDelta = bonus;
            int transfer = Allowed(weights, style + bonus);
            if (transfer == 0) Weights = weights;
            else
            {
                var adjusted = weights.ToArray();
                adjusted[0] -= transfer;
                adjusted[1] += transfer;
                Weights = Array.AsReadOnly(adjusted);
            }
        }
    }

    internal readonly struct ServicePersonality
    {
        internal readonly string Style, Skill;
        internal readonly bool Welcome, Regular, Backup;
        internal bool Active => Style != null && (Style != "standard" || Skill != "none");

        internal ServicePersonality(string style, string skill, bool welcome = false,
            bool regular = false, bool backup = false)
        {
            Style = style;
            Skill = skill;
            Welcome = welcome;
            Regular = regular;
            Backup = backup;
        }

        internal PersonalityEffect Evaluate(IReadOnlyList<int> weights, int turn, List<NormalPlayTurnV2> actions)
        {
            int style = Style == "early" ? (turn <= 5 ? 1 : -1) : Style == "late" && turn >= 6 ? 3 : 0;
            int bonus = Skill switch
            {
                "start" when turn == 1 => 3,
                "focus" when turn == 6 => 5,
                "welcome" when Welcome && actions.Count == 1 => 8,
                "backup" when Backup && turn == 1 => 6,
                "comfort" when Regular && actions.Count > 0 &&
                    actions.FindIndex(t => t.ReactionId == "confused" || t.ReactionId == "refuse") == actions.Count - 1 => 8,
                _ => 0
            };
            return new PersonalityEffect(weights, style, Skill, bonus);
        }
    }

    public sealed class PlayEntryV3
    {
        public EntryKindV3 Kind => Action == null ? EntryKindV3.Switch : EntryKindV3.Action;
        public string From { get; }
        public string To { get; }
        public NormalPlayStateV2 Before { get; }
        public NormalPlayStateV2 After { get; }
        // Only an action has a reaction, rolls and an asset.
        public NormalPlayTurnV2 Action { get; }
        public PersonalityEffect Personality { get; }

        internal PlayEntryV3(string from, string to, NormalPlayStateV2 before, NormalPlayStateV2 after,
            NormalPlayTurnV2 action, PersonalityEffect personality = null)
        {
            From = from;
            To = to;
            Before = before;
            After = after;
            Action = action;
            Personality = personality;
        }
    }

    // A command belongs to one session and one rendering of its controls.
    public sealed class PlayCursor
    {
        public string InteractionId { get; }
        public int Turns { get; }
        public int Revision { get; }
        internal PlayCursor(string id, int turns, int revision)
        {
            InteractionId = id;
            Turns = turns;
            Revision = revision;
        }
    }

    // One employee and one package per session. Cell lookup and loading are scoped
    // to that employee; arguments are interaction, action, reaction and (for loading) visit.
    public sealed class NormalPlaySessionV3
    {
        public const int DefaultTurnLimit = 10;
        public const int DefaultStamina = 17;

        private readonly List<PlayEntryV3> entries = new List<PlayEntryV3>();
        private readonly List<NormalPlayTurnV2> actions = new List<NormalPlayTurnV2>();
        private readonly Func<string, string, string, bool> hasCell;
        private readonly Func<string, string, string, int, NormalPlayAsset> load;
        private bool busy;

        public IReadOnlyList<string> Interactions { get; }
        public IReadOnlyList<PlayEntryV3> History { get; }
        public int TurnLimit { get; }
        public int InitialStamina { get; }
        public int ActionCount => actions.Count;
        public int Remaining => TurnLimit - State.Turns;
        public NormalPlayStateV2 State { get; private set; }
        public PlayCursor Cursor { get; private set; }
        public string InteractionId => Cursor.InteractionId;
        public PlayPhaseV3 Phase { get; private set; }
        public NormalPlayScoreV2 Score { get; private set; }
        public int? Fee => Phase == PlayPhaseV3.Finished ? Score?.Fee ?? 0 : (int?)null;
        public string AssetError { get; private set; }

        public NormalPlaySessionV3(IEnumerable<string> interactions, string initial, bool matches, uint seed,
            Func<string, string, string, bool> hasCell, Func<string, string, string, int, NormalPlayAsset> load)
            : this(interactions, initial, matches, seed, DefaultTurnLimit, DefaultStamina, hasCell, load) { }

        public NormalPlaySessionV3(IEnumerable<string> interactions, string initial, bool matches, uint seed,
            int turnLimit, int stamina, Func<string, string, string, bool> hasCell,
            Func<string, string, string, int, NormalPlayAsset> load)
        {
            if (turnLimit != 5 && turnLimit != 10 && turnLimit != 20)
                throw new ArgumentOutOfRangeException(nameof(turnLimit));
            if (stamina <= 0) throw new ArgumentOutOfRangeException(nameof(stamina));
            this.hasCell = hasCell ?? throw new ArgumentNullException(nameof(hasCell));
            this.load = load ?? throw new ArgumentNullException(nameof(load));
            Interactions = Array.AsReadOnly(interactions.ToArray());
            if (Interactions.Any(string.IsNullOrWhiteSpace) || Interactions.Distinct().Count() != Interactions.Count ||
                !Interactions.Contains(initial)) throw new ArgumentException(nameof(interactions));
            History = entries.AsReadOnly();
            TurnLimit = turnLimit;
            InitialStamina = stamina;
            Cursor = new PlayCursor(initial, 0, 0);
            State = new NormalPlayStateV2(matches, seed, 0, stamina, 0, 0, 0, null, null, null, false, NormalPlayEndV2.None);
            if (Availability(initial) != SwitchBlock.None) throw new InvalidDataException("開始可能な行動がありません。");
        }

        private int? affinityPoints;
        internal ServicePersonality Personality { get; private set; }

        internal NormalPlaySessionV3 SetPersonality(ServicePersonality value)
        {
            if (busy || State.Turns != 0 || Phase != PlayPhaseV3.Ready)
                throw new InvalidOperationException("開始後は個性を変更できません。");
            Personality = value;
            return this;
        }
        internal void SetAffinity(int stars, int points)
        {
            if (State.Turns != 0 || Phase != PlayPhaseV3.Ready || affinityPoints.HasValue)
                throw new InvalidOperationException();
            affinityPoints = points;
            if (State.Matches != (stars > 0))
                State = new NormalPlayStateV2(stars > 0, State.Seed, 0, InitialStamina, 0, 0, 0,
                    null, null, null, false, NormalPlayEndV2.None);
        }

        // Stage a whole floor turn without advancing another seat on a failed load.
        // State, history entries and assets are immutable. Only the lists need copying.
        internal NormalPlaySessionV3 ForkForCommit() => new NormalPlaySessionV3(this);

        private NormalPlaySessionV3(NormalPlaySessionV3 source)
        {
            hasCell = source.hasCell;
            load = source.load;
            Interactions = source.Interactions;
            TurnLimit = source.TurnLimit;
            InitialStamina = source.InitialStamina;
            Phase = source.Phase;
            Score = source.Score;
            affinityPoints = source.affinityPoints;
            Personality = source.Personality;
            State = source.State;
            Cursor = new PlayCursor(source.InteractionId, State.Turns, source.Cursor.Revision);
            entries.AddRange(source.entries);
            actions.AddRange(source.actions);
            History = entries.AsReadOnly();
        }

        private bool Valid(PlayCursor cursor, PlayPhaseV3 phase) =>
            !busy && Phase == phase && cursor == Cursor && cursor.Turns == State.Turns;

        private void Transition(PlayPhaseV3 phase, string interaction)
        {
            Cursor = new PlayCursor(interaction, State.Turns, Cursor.Revision + 1);
            Phase = phase;
        }

        private bool Complete(string id, string action) =>
            NormalPlayRulesV2.Reactions.All(r => hasCell(id, action, r));

        private SwitchBlock Availability(string id)
        {
            var reason = SwitchBlock.MissingCells;
            foreach (var action in NormalPlayRulesV2.Actions)
            {
                if (!Complete(id, action)) continue;
                if (State.Stamina >= NormalPlayRulesV2.StaminaCost(action)) return SwitchBlock.None;
                reason = SwitchBlock.Stamina;
            }
            return reason;
        }

        public SwitchBlock CheckSwitch(string target)
        {
            if (busy || (Phase != PlayPhaseV3.Ready && Phase != PlayPhaseV3.ChoosingInteraction)) return SwitchBlock.Busy;
            if (!Interactions.Contains(target)) return SwitchBlock.Unknown;
            if (target == InteractionId) return SwitchBlock.Same;
            if (ActionCount == 0) return SwitchBlock.FirstAction;
            if (State.RecoveryOnly) return SwitchBlock.RecoveryOnly;
            if (entries[entries.Count - 1].Kind == EntryKindV3.Switch) return SwitchBlock.Consecutive;
            if (Remaining < 2) return SwitchBlock.LastTurn;
            return Availability(target);
        }

        public bool TryChoose(PlayCursor cursor)
        {
            if (!Valid(cursor, PlayPhaseV3.Ready) || !Interactions.Any(id => CheckSwitch(id) == SwitchBlock.None))
                return false;
            Transition(PlayPhaseV3.ChoosingInteraction, InteractionId);
            return true;
        }

        public bool TrySwitch(PlayCursor cursor, string target)
        {
            if (!Valid(cursor, PlayPhaseV3.ChoosingInteraction) || CheckSwitch(target) != SwitchBlock.None) return false;
            var s = State;
            // Break action streaks without rolling, spending stamina or resetting once-only effects.
            var after = new NormalPlayStateV2(s.Matches, s.Seed, s.Turns + 1, s.Stamina, s.Intimacy,
                s.Excitement, s.Burden, null, null, null, s.RecoveryUsed, NormalPlayEndV2.None, s.Captured, s.Opened);
            entries.Add(new PlayEntryV3(InteractionId, target, s, after, null));
            State = after;
            Transition(PlayPhaseV3.Unread, target);
            return true;
        }

        public ActionBlockV2 CheckAction(string action)
        {
            if (busy || Phase != PlayPhaseV3.Ready) return ActionBlockV2.Busy;
            var block = NormalPlayRulesV2.Check(State, action);
            if (block != ActionBlockV2.None) return block;
            return Complete(InteractionId, action) ? ActionBlockV2.None : ActionBlockV2.MissingCells;
        }

        public ActionBlockV2 TryPlay(PlayCursor cursor, string action)
        {
            if (cursor != Cursor) return ActionBlockV2.Stale;
            var block = CheckAction(action);
            if (block != ActionBlockV2.None) return block;
            busy = true;
            AssetError = null;
            try
            {
                var id = InteractionId;
                var effect = Personality.Active
                    ? Personality.Evaluate(NormalPlayRulesV2.Weights(State, action), State.Turns + 1, actions)
                    : null;
                var t = effect == null ? NormalPlayRulesV2.PreviewWithLimit(State, action, true, TurnLimit)
                    : NormalPlayRulesV2.DrawTurn(State, action, true, TurnLimit, effect.Weights);
                var cell = t.SpecialCounts && t.OpenSucceeded && hasCell(id, t.SpecialId, t.ReactionId)
                    ? t.SpecialId : action;
                int visit = entries.Count(e => e.From == id && e.Action != null &&
                    e.Action.AssetActionId == cell && e.Action.ReactionId == t.ReactionId);
                var asset = load(id, cell, t.ReactionId, visit) ?? throw new InvalidDataException("採用素材がありません。");
                var turn = new NormalPlayTurnV2(State, t.After, t.Weights, t.Roll, t.ReactionSeed, t.OpenRoll,
                    asset, cell, visit);
                entries.Add(new PlayEntryV3(id, id, State, turn.After, turn, effect));
                actions.Add(turn);
                State = turn.After;
                Transition(PlayPhaseV3.Unread, id);
                return ActionBlockV2.None;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                AssetError = ex.Message;
                return ActionBlockV2.AssetFailure;
            }
            finally { busy = false; }
        }

        private NormalPlayScoreV2 Evaluate(NormalPlayStateV2 final) =>
            ActionCount == 0 ? null : new NormalPlayScoreV2(final, actions, TurnLimit, ActionCount, affinityPoints);

        public int? ManualFeeEstimate => !busy && (Phase == PlayPhaseV3.Ready || Phase == PlayPhaseV3.ConfirmingEnd)
            ? Evaluate(State.Finish())?.Fee ?? 0 : (int?)null;

        public bool TryRead(PlayCursor cursor)
        {
            if (!Valid(cursor, PlayPhaseV3.Unread)) return false;
            if (State.End == NormalPlayEndV2.None) Transition(PlayPhaseV3.Ready, InteractionId);
            else Finish(State);
            return true;
        }

        public bool TryConfirmEnd(PlayCursor cursor)
        {
            if (!Valid(cursor, PlayPhaseV3.Ready)) return false;
            Transition(PlayPhaseV3.ConfirmingEnd, InteractionId);
            return true;
        }

        public bool TryBack(PlayCursor cursor)
        {
            if (!Valid(cursor, PlayPhaseV3.ChoosingInteraction) && !Valid(cursor, PlayPhaseV3.ConfirmingEnd)) return false;
            Transition(PlayPhaseV3.Ready, InteractionId);
            return true;
        }

        public bool TryEnd(PlayCursor cursor)
        {
            if (!Valid(cursor, PlayPhaseV3.ConfirmingEnd)) return false;
            Finish(State.Finish());
            return true;
        }

        private void Finish(NormalPlayStateV2 final)
        {
            State = final;
            Score = Evaluate(final);
            Transition(PlayPhaseV3.Finished, InteractionId);
        }

        public void RequireReload()
        {
            if (busy) throw new InvalidOperationException();
            Transition(PlayPhaseV3.ReloadRequired, InteractionId);
        }
    }
}

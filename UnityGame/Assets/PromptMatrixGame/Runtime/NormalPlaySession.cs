using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    public enum NormalPlayEnd { None, Manual, Stamina, TurnLimit }

    public sealed class NormalPlayAsset
    {
        public string CandidateId { get; }
        public string ImagePath { get; }
        public string Dialogue { get; }
        public string Narration { get; }
        public string PartnerDialogue { get; }
        public string PreDialogueNarration { get; }

        public NormalPlayAsset(string candidateId, string imagePath, string dialogue, string narration)
            : this(candidateId, imagePath, dialogue, narration, false) { }

        internal NormalPlayAsset(string candidateId, string imagePath, string dialogue, string narration, bool allowMissingNarration,
            string partnerDialogue = null, string preDialogueNarration = null)
        {
            if (new[] { candidateId, imagePath, dialogue }.Any(string.IsNullOrWhiteSpace)
                || (!allowMissingNarration && string.IsNullOrWhiteSpace(narration)))
                throw new InvalidDataException("採用候補・画像・日本語文章が不足しています。");
            CandidateId = candidateId;
            ImagePath = imagePath;
            Dialogue = dialogue;
            Narration = narration;
            PartnerDialogue = partnerDialogue;
            PreDialogueNarration = preDialogueNarration;
        }
    }

    public readonly struct ReactionDraw
    {
        public string ReactionId { get; }
        public uint NextSeed { get; }
        public int Roll { get; }
        public int NormalWeight { get; }
        public int ConfusedWeight { get; }
        public int Cost { get; }

        internal ReactionDraw(string reactionId, uint nextSeed, int roll, int normalWeight, int confusedWeight, int cost)
        {
            ReactionId = reactionId;
            NextSeed = nextSeed;
            Roll = roll;
            NormalWeight = normalWeight;
            ConfusedWeight = confusedWeight;
            Cost = cost;
        }
    }

    public static class NormalPlayRules
    {
        public const string MatchPartner = "match_partner";
        public const string MoveIntensely = "move_intensely";
        public const string Normal = "normal";
        public const string Confused = "confused";
        public const uint DefaultSeed = 1077;
        public const int DefaultStamina = 5;
        public const int TurnLimit = 3;
        private const ulong RandomRange = 4294967296UL;

        public static int StaminaCost(string actionId)
        {
            if (actionId == MatchPartner) return 1;
            if (actionId == MoveIntensely) return 2;
            throw new ArgumentException("未対応の行動です。", nameof(actionId));
        }

        public static ReactionDraw Draw(string actionId, bool matches, string previousReaction, int stamina, uint seed)
        {
            var cost = StaminaCost(actionId);
            var matchPartner = actionId == MatchPartner;
            var adjustment = matches ? 15 : 0;
            if (matchPartner && previousReaction == Confused) adjustment += 20;
            if (stamina <= 2) adjustment -= matchPartner ? 10 : 25;
            var normalWeight = Math.Max(0, (matchPartner ? 60 : 40) + adjustment);
            var confusedWeight = Math.Max(0, (matchPartner ? 40 : 60) - adjustment);
            var nextSeed = (uint)((1664525UL * seed + 1013904223UL) % RandomRange);
            var roll = (int)((ulong)nextSeed * (ulong)(normalWeight + confusedWeight) / RandomRange);
            return new ReactionDraw(SelectReaction(roll, normalWeight, confusedWeight), nextSeed, roll,
                normalWeight, confusedWeight, cost);
        }

        public static string SelectReaction(int roll, int normalWeight, int confusedWeight)
        {
            var total = (long)normalWeight + confusedWeight;
            if (normalWeight < 0 || confusedWeight < 0 || total == 0)
                throw new InvalidDataException("反応の重みが不正です。");
            if (roll < 0 || roll >= total)
                throw new ArgumentOutOfRangeException(nameof(roll));
            return roll < normalWeight ? Normal : Confused;
        }
    }

    public sealed class NormalPlayTurn
    {
        public string ActionId { get; }
        public ReactionDraw Draw { get; }
        public NormalPlayAsset Asset { get; }
        public int Stamina { get; }
        public int Number { get; }
        public NormalPlayEnd End { get; }

        internal NormalPlayTurn(string actionId, ReactionDraw draw, NormalPlayAsset asset, int stamina, int number)
        {
            ActionId = actionId;
            Draw = draw;
            Asset = asset;
            Stamina = stamina;
            Number = number;
            End = stamina == 0 ? NormalPlayEnd.Stamina :
                number == NormalPlayRules.TurnLimit ? NormalPlayEnd.TurnLimit : NormalPlayEnd.None;
        }
    }

    // The host checks and decodes the selected asset synchronously. A failed read never commits the draw.
    public sealed class NormalPlaySession
    {
        private readonly Func<string, string, int, NormalPlayAsset> loadAsset;
        private readonly List<NormalPlayTurn> history = new List<NormalPlayTurn>();
        private bool resolving;
        public IReadOnlyList<NormalPlayTurn> History { get; }
        public IReadOnlyList<string> AvailableActions { get; }
        public int Stamina { get; private set; }
        public uint Seed { get; private set; }
        public bool Matches { get; }
        public NormalPlayEnd End { get; private set; }

        public NormalPlaySession(IEnumerable<string> employeeFeatures, IEnumerable<string> customerPreferences,
            IEnumerable<string> declaredActions, Func<string, string, bool> hasCell,
            Func<string, string, NormalPlayAsset> loadAsset,
            int initialStamina = NormalPlayRules.DefaultStamina, uint seed = NormalPlayRules.DefaultSeed)
            : this(employeeFeatures, customerPreferences, declaredActions, hasCell,
                loadAsset == null ? null : (action, reaction, _) => loadAsset(action, reaction), initialStamina, seed)
        {
        }

        public NormalPlaySession(IEnumerable<string> employeeFeatures, IEnumerable<string> customerPreferences,
            IEnumerable<string> declaredActions, Func<string, string, bool> hasCell,
            Func<string, string, int, NormalPlayAsset> loadAsset,
            int initialStamina = NormalPlayRules.DefaultStamina, uint seed = NormalPlayRules.DefaultSeed)
        {
            if (initialStamina <= 0) throw new ArgumentOutOfRangeException(nameof(initialStamina));
            this.loadAsset = loadAsset ?? throw new ArgumentNullException(nameof(loadAsset));
            Stamina = initialStamina;
            Seed = seed;
            Matches = employeeFeatures.Intersect(customerPreferences, StringComparer.Ordinal).Any();
            History = history.AsReadOnly();
            AvailableActions = Array.AsReadOnly(new[] { NormalPlayRules.MatchPartner, NormalPlayRules.MoveIntensely }
                .Where(action => declaredActions.Contains(action, StringComparer.Ordinal)
                    && hasCell(action, NormalPlayRules.Normal) && hasCell(action, NormalPlayRules.Confused)).ToArray());
            if (AvailableActions.Count == 0)
                throw new InvalidDataException("通常交流を開始するための反応素材が不足しています。");
        }

        public bool TryPlay(string actionId, int expectedTurnCount, out NormalPlayTurn turn, out string error)
        {
            turn = null;
            error = null;
            if (resolving || End != NormalPlayEnd.None || expectedTurnCount != history.Count || !AvailableActions.Contains(actionId))
            {
                error = "この状態では行動できません。";
                return false;
            }

            resolving = true;
            try
            {
                var previous = history.Count == 0 ? null : history[history.Count - 1].Draw.ReactionId;
                var draw = NormalPlayRules.Draw(actionId, Matches, previous, Stamina, Seed);
                try
                {
                    var visits = history.Count(previousTurn => previousTurn.ActionId == actionId && previousTurn.Draw.ReactionId == draw.ReactionId);
                    var asset = loadAsset(actionId, draw.ReactionId, visits)
                        ?? throw new InvalidDataException("採用素材がありません。");
                    turn = new NormalPlayTurn(actionId, draw, asset, Math.Max(0, Stamina - draw.Cost), history.Count + 1);
                }
                catch (IOException ex)
                {
                    error = actionId + " × " + draw.ReactionId + "：" + ex.Message;
                    return false;
                }
                catch (InvalidDataException ex)
                {
                    error = actionId + " × " + draw.ReactionId + "：" + ex.Message;
                    return false;
                }

                history.Add(turn);
                Stamina = turn.Stamina;
                Seed = draw.NextSeed;
                End = turn.End;
                return true;
            }
            finally { resolving = false; }
        }

        public bool TryEnd(int expectedTurnCount)
        {
            if (resolving || End != NormalPlayEnd.None || expectedTurnCount != history.Count) return false;
            End = NormalPlayEnd.Manual;
            return true;
        }
    }
}

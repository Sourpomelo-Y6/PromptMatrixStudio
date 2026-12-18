using System;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

namespace Trial7D
{
    public enum Style { Match, Intense, Direct, Alternate, Recover, Special, Adaptive }

    public sealed class Stats
    {
        public string Model, Policy;
        public bool Affinity;
        public int Stamina, Limit, Count;
        public double Satisfaction, Turns, Remaining, Burden, Intimacy, Excitement;
        public double Capture, Open, Together, AnySpecial, Forced, Exhausted, Manual, Complete;
        public double Down, Refused, Overload, LowScore, HighScore;
        public int Normal, Favorable, Eager, Confused, Refuse, Collapse, Feints;
        public int P10, Median, P90;
        readonly int[] histogram = new int[101];

        internal void Add(Visit v)
        {
            int score = v.Points.Total;
            histogram[score]++;
            Satisfaction += score;
            if (score < 40) LowScore++;
            if (score >= 80) HighScore++;
            Count++;
            Turns += v.Steps.Count;
            var final = v.Steps[v.Steps.Count - 1].After;
            Remaining += final.Stamina;
            Burden += final.Burden;
            Intimacy += final.Intimacy;
            Excitement += final.Excitement;
            if (final.Captured) Capture++;
            if (final.Opened) Open++;
            if (final.Captured || final.Opened) AnySpecial++;
            foreach (var step in v.Steps) {
                if (step.Special == "capture_and_open") Together++;
                if (step.After.Last == 'F') Feints++;
                switch (step.Reaction) {
                    case "normal": Normal++; break;
                    case "favorable": Favorable++; break;
                    case "eager": Eager++; break;
                    case "confused": Confused++; break;
                    case "refuse": Refuse++; break;
                    case "down": Collapse++; break;
                    default: throw new InvalidOperationException(step.Reaction);
                }
            }
            switch (v.End) {
                case "Down": Down++; break;
                case "Burden": Overload++; break;
                case "Refusal": Refused++; break;
                case "Manual": Manual++; break;
                case "Stamina": Exhausted++; break;
                case "TurnLimit": Complete++; break;
                default: throw new InvalidOperationException(v.End);
            }
        }

        int Percentile(double fraction)
        {
            int n = 0;
            for (int i=0; i<histogram.Length; i++) {
                n += histogram[i];
                if (n >= Count * fraction) return i;
            }
            throw new InvalidOperationException();
        }

        internal void Finish()
        {
            if (Normal+Favorable+Eager+Confused+Refuse+Collapse != Turns ||
                Count != Manual+Exhausted+Complete+Down+Overload+Refused)
                throw new InvalidOperationException("Unbalanced totals");
            P10 = Percentile(.1); Median = Percentile(.5); P90 = Percentile(.9);
            double Mean(double value) => Math.Round(value / Count, 4);
            double Rate(double value) => Mean(value * 100);
            Satisfaction = Mean(Satisfaction); Turns = Mean(Turns); Remaining = Mean(Remaining);
            Intimacy = Mean(Intimacy); Excitement = Mean(Excitement); Burden = Mean(Burden);
            Capture = Rate(Capture); Open = Rate(Open); Together = Rate(Together);
            AnySpecial = Rate(AnySpecial); Forced = Rate(Down+Overload+Refused);
            Manual = Rate(Manual); Exhausted = Rate(Exhausted); Complete = Rate(Complete);
            Down = Rate(Down); Overload = Rate(Overload); Refused = Rate(Refused);
            LowScore = Rate(LowScore); HighScore = Rate(HighScore);
        }
    }

    public sealed class Balance
    {
        readonly HeartTrial trial;
        readonly ScoreTrial scoring;
        readonly bool affinity;
        public Balance(HeartTrial trial, bool affinity)
        {
            this.trial = trial;
            this.affinity = affinity;
            scoring = new ScoreTrial(trial, affinity);
        }

        char Choose(Style style, State s, int i, int limit, int stopAt)
        {
            if (s.Reaction == 4) return 'M';
            if (style == Style.Adaptive && s.Burden >= stopAt) return '-';
            char action;
            switch (style) {
                case Style.Match: return 'M';
                case Style.Direct: return 'D';
                case Style.Intense: action = 'I'; break;
                case Style.Alternate: action = i % 2 == 0 ? 'M' : 'I'; break;
                case Style.Recover: action = s.Reaction == 3 || s.Burden >= 40 ? 'M' : 'I'; break;
                case Style.Special:
                    if (trial.CanCapture(s) && (i >= 4 || i == limit-1 || s.Stamina <= 2)) return 'C';
                    action = i == limit-1 ? 'M' : (i % 2 == 0 ? 'I' : 'M');
                    break;
                case Style.Adaptive:
                    if (s.Reaction == 3 || s.Burden >= 40) return 'M';
                    if (trial.CanCapture(s)) return 'C';
                    if (i >= 2 && s.Last == s.Prior && s.Last != 'F' && s.Excitement < 80) return 'F';
                    if (s.Burden >= 30 || s.Stamina <= limit-i || s.Excitement >= 80) return 'M';
                    action = s.Intimacy < 30 && s.Last == 'I' ? 'M' : 'I';
                    break;
                default: throw new ArgumentOutOfRangeException();
            }
            return action == 'I' && s.Stamina < 2 ? 'M' : action;
        }

        Visit Legacy(Style style, uint seed)
        {
            var steps = new List<Step>();
            var state = HeartTrial.Start;
            state.Stamina = NormalPlayRules.DefaultStamina;
            string previous = null;
            int total = 50 + (affinity ? 10 : 0);
            for (int i=0; i<NormalPlayRules.TurnLimit && state.Stamina > 0; i++) {
                bool intense = style == Style.Intense || (style == Style.Alternate && i%2 == 1) ||
                    (style == Style.Recover && previous != NormalPlayRules.Confused);
                string id = intense ? NormalPlayRules.MoveIntensely : NormalPlayRules.MatchPartner;
                var draw = NormalPlayRules.Draw(id, affinity, previous, state.Stamina, seed);
                state.Stamina = Math.Max(0, state.Stamina - draw.Cost);
                previous = draw.ReactionId;
                seed = draw.NextSeed;
                total += previous == NormalPlayRules.Normal ? 10 : -10;
                steps.Add(new Step { Turn=i+1, Reaction=previous, Action=id, After=state, Seed=seed });
            }
            if (state.Stamina == 0) total -= 10;
            return new Visit { Steps=steps, End=state.Stamina == 0 ? "Stamina" : "TurnLimit",
                Points=new Score { Base=total } };
        }

        public Visit Run(Style style, uint seed, int stamina, int limit, string model)
        {
            if (model == "V1") return Legacy(style, seed);
            bool recovery = model == "Recovery" || model == "TunedRecovery";
            bool limited = model == "TunedLimited";
            bool tuned = model.StartsWith("Tuned", StringComparison.Ordinal);
            string end = null;
            bool refused = false, usedRetry = false;
            var steps = trial.PlayPolicy(stamina, limit, seed,
                (s,i) => Choose(style,s,i,limit,model == "Stop70" ? 70 : 50),
                step => {
                    bool retry = recovery || (limited && !usedRetry && step.After.Burden < 40);
                    end = ScoreTrial.Reason(step, !retry || refused, limit);
                    refused = step.Reaction == "refuse";
                    usedRetry |= refused;
                    return end != null;
                });
            if (end == null && (style != Style.Adaptive || steps.Count == 0 || steps[steps.Count-1].After.Burden < 50))
                throw new InvalidOperationException("Unexpected unavailable action");
            var v = scoring.Grade(new Visit { Steps=steps, Seed=seed, End=end ?? "Manual" });
            if ((model == "EndEase" || tuned) && end == "Stamina" &&
                steps.Count == limit && v.Points.Ending == -8) v.Points.Ending = -3;
            return v;
        }

        public Stats Measure(Style style, int count, int stamina, int limit, string model)
        {
            var stats = new Stats { Model=model, Policy=style.ToString(), Affinity=affinity,
                Stamina=stamina, Limit=limit };
            for (int i=0; i<count; i++)
                stats.Add(Run(style, unchecked((uint)i * 2654435761u), stamina, limit, model));
            stats.Finish();
            return stats;
        }
    }
}

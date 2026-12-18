using System;
using System.Collections.Generic;

namespace Trial7D
{
    public sealed class Score
    {
        public int Base = 40, Affinity, Reactions, Intimacy, Excitement, Burden, Special, Ending;
        public int Raw => Base + Affinity + Reactions + Intimacy + Excitement + Burden + Special + Ending;
        public int Total => Math.Clamp(Raw, 0, 100);
    }

    public sealed class Visit
    {
        public uint Seed;
        public string Order, Unplayed, End;
        public List<Step> Steps;
        public Score Points;
        public int? FlatTotal;
    }

    public sealed class Comparison
    {
        public int Trials, Eligible, ManualWins, RecoveryWins, Ties;
        public int ForcedIntense, ForcedRecovery, Simultaneous, SimultaneousExhausted;
        public int Refused, Recovered;
        public uint? ExampleSeed, RefusalOverlapSeed;
        public double Manual, FlatManual, Intense, Recovery;
    }

    public sealed class ScoreTrial
    {
        readonly HeartTrial trial;
        readonly bool affinity;
        public ScoreTrial(HeartTrial trial, bool affinity)
        {
            this.trial = trial;
            this.affinity = affinity;
        }

        public static string Reason(Step step, bool stopForRefusal, int limit = 5)
        {
            if (step.Reaction == "down") return "Down";
            if (step.After.Burden >= 100) return "Burden";
            if (stopForRefusal && step.Reaction == "refuse") return "Refusal";
            if (step.After.Stamina == 0) return "Stamina";
            if (step.Turn >= limit) return "TurnLimit";
            return null;
        }

        public static int Ending(string end, int burden, bool together, bool flat)
        {
            switch (end) {
                case "Down": return -20;
                case "Burden": return -15;
                case "Refusal": return -12;
                case "Stamina": return together && !flat ? -2 : -8;
                case "TurnLimit": return 0;
                case "Manual": return flat ? -10 : -10 + Math.Clamp(burden - 30, 0, 40) / 4;
                default: throw new ArgumentException(end);
            }
        }

        static int Reaction(string id) => id switch {
            "normal" => 2, "favorable" => 4, "eager" => 5,
            "confused" => -3, "refuse" => -7, "down" => -10,
            _ => throw new ArgumentException(id)
        };

        public static int Special(string id) => id switch {
            "" => 0, "capture_heart" => 7, "open_heart" => 7, "capture_and_open" => 18,
            _ => throw new ArgumentException(id)
        };

        // Manual is an explicit request after the specified actions, never a fallback
        // for a locked capture, a failed action, or a mandatory end.
        public Visit Evaluate(string order, uint seed, bool manual, bool recovery)
        {
            string end = null;
            bool refused = false;
            var steps = trial.Play(order, seed, step => {
                end = Reason(step, !recovery || refused);
                if (end != null) return true;
                refused = step.Reaction == "refuse";
                return refused && step.Turn < order.Length && order[step.Turn] != 'M';
            });
            var v = new Visit { Order=order, Seed=seed, Steps=steps, Unplayed=order.Substring(steps.Count) };
            v.End = end ?? (v.Unplayed.Length > 0 ? "Blocked" :
                !manual ? "Pending" : steps.Count == 0 ? "Cancelled" : "Manual");
            if (v.End == "Blocked" || v.End == "Pending" || v.End == "Cancelled") return v;

            return Grade(v);
        }

        public Visit Grade(Visit v)
        {
            var steps = v.Steps;
            var last = steps[steps.Count - 1];
            var state = last.After;
            bool simultaneous = last.Special == "capture_and_open" && last.Reaction != "refuse";
            var score = new Score {
                Affinity = affinity ? 5 : 0,
                Intimacy = state.Intimacy / 10, Excitement = state.Excitement / 10,
                Burden = -(state.Burden / 5),
                Ending = Ending(v.End, state.Burden, simultaneous, false)
            };
            foreach (var step in steps) {
                score.Reactions += Reaction(step.Reaction);
                // Keep the raw 7-D-4 result, but do not reward a refused action.
                if (step.Reaction != "refuse") score.Special += Special(step.Special);
            }
            v.Points = score;
            v.FlatTotal = Math.Clamp(score.Raw - score.Ending + Ending(v.End, state.Burden, simultaneous, true), 0, 100);
            return v;
        }

        static bool Forced(Visit v) => v.End == "Down" || v.End == "Burden" || v.End == "Refusal";

        public Comparison Compare(int count)
        {
            var c = new Comparison { Trials=count };
            for (int i=0; i<count; i++) {
                uint seed = unchecked((uint)i * 2654435761u);
                var capture = Evaluate("IMIMC", seed, false, false);
                if (capture.Steps.Exists(s => s.Special == "capture_and_open")) {
                    c.Simultaneous++;
                    if (capture.End == "Stamina") c.SimultaneousExhausted++;
                    if (capture.End == "Refusal") c.RefusalOverlapSeed ??= seed;
                }
                var stop = Evaluate("III", seed, true, false);
                if (stop.End == "Refusal") {
                    c.Refused++;
                    string follow = new string('I', stop.Steps.Count) + new string('M', 5 - stop.Steps.Count);
                    var retried = Evaluate(follow, seed, false, true);
                    if (retried.End == "TurnLimit" || retried.End == "Stamina") c.Recovered++;
                }
                if (stop.End != "Manual" || stop.Steps[2].After.Burden < 70) continue;
                var intense = Evaluate("IIII", seed, false, false);
                var recovery = Evaluate("IIIMM", seed, false, false);
                c.Eligible++;
                c.Manual += stop.Points.Total;
                c.FlatManual += stop.FlatTotal.Value;
                c.Intense += intense.Points.Total;
                c.Recovery += recovery.Points.Total;
                if (Forced(intense)) c.ForcedIntense++;
                if (Forced(recovery)) c.ForcedRecovery++;
                if (stop.Points.Total > intense.Points.Total) c.ManualWins++;
                else if (stop.Points.Total == intense.Points.Total) c.Ties++;
                if (recovery.Points.Total > stop.Points.Total) c.RecoveryWins++;
                if (Forced(intense) && recovery.Points.Total > stop.Points.Total) c.ExampleSeed ??= seed;
            }
            if (c.Eligible > 0) {
                c.Manual /= c.Eligible;
                c.FlatManual /= c.Eligible;
                c.Intense /= c.Eligible;
                c.Recovery /= c.Eligible;
            }
            return c;
        }
    }
}

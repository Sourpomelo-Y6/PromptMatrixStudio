using System;
using System.Collections.Generic;

namespace Trial7D
{
    public sealed class Rates
    {
        public string Order;
        public double Reached, Capture, Open, Together;
        public bool SeedTogether;
    }

    public sealed class Sample
    {
        public int Count, Capture, Open, Together;
        public uint? ExampleSeed;
    }

    public struct State
    {
        public int Stamina, Intimacy, Excitement, Burden;
        public char Last, Prior;
        public int Reaction;
        public bool Captured, Opened;
    }

    public sealed class Step
    {
        public int Turn;
        public string Action, Reaction, Special;
        public State After;
        public uint Seed;
        public int? OpenRoll;
    }

    // D/M/I/F are the four basic actions, C is capture. The host supplies
    // 7-D-3 reaction weights and both sets of state deltas.
    public sealed class HeartTrial
    {
        const string Codes = "DMIFC";
        readonly Dictionary<(char,int,int), int[]> cache = new Dictionary<(char,int,int), int[]>();
        public Func<char,State,int[]> GetWeights;
        public int[][] Actions, Reactions;
        public string[] ActionIds, ReactionIds;
        public int OpenMin = 70, CaptureMin = 80, Chance = 50;
        public bool Before, DiminishingMatch;
        public static State Start => new State { Stamina = 8, Reaction = -1 };
        public bool CanCapture(State s) => !s.Captured && s.Stamina >= 2 &&
            s.Excitement >= CaptureMin && s.Burden <= 40;
        public bool CanOpen(State s) => !s.Opened && s.Intimacy >= OpenMin && s.Burden <= 30;

        int[] Weights(char action, State s)
        {
            // Cache only equivalent inputs to Get-TrialWeights. Each instance has fixed affinity.
            int flags = (s.Stamina <= 2 ? 1 : 0) | (s.Intimacy >= 40 ? 2 : 0) |
                (s.Excitement >= 50 ? 4 : 0) | (s.Burden >= 40 ? 8 : 0) |
                (s.Burden >= 70 ? 16 : 0) | (s.Last == 'F' ? 32 : 0) |
                (s.Last != 0 && s.Last == s.Prior ? 64 : 0);
            var key = (action, flags, s.Reaction);
            if (!cache.TryGetValue(key, out var values)) {
                values = GetWeights(action, s);
                if (values.Length != 6 || Array.Exists(values, x => x < 0) || Total(values) == 0)
                    throw new InvalidOperationException("Invalid reaction weights");
                cache.Add(key, values);
            }
            return values;
        }

        static int Total(int[] weights)
        {
            int sum = 0;
            foreach (int w in weights) sum += w;
            return sum;
        }

        State Advance(State s, char action, int reaction)
        {
            var a = Actions[Codes.IndexOf(action)];
            var r = Reactions[reaction];
            s.Stamina -= a[0];
            bool repeated = DiminishingMatch && action == 'M' && s.Last == 'M' && s.Prior == 'M'
                && s.Burden < 20 && s.Reaction != 3 && s.Reaction != 4;
            s.Intimacy = Math.Clamp(s.Intimacy + (repeated ? 5 : a[1]) + r[0], 0, 100);
            s.Excitement = Math.Clamp(s.Excitement + a[2] + r[1], 0, 100);
            s.Burden = Math.Clamp(s.Burden + a[3] + r[2], 0, 100);
            s.Prior = s.Last;
            s.Last = action;
            s.Reaction = reaction;
            s.Captured |= action == 'C';
            return s;
        }

        bool Allowed(State s, char action) => s.Reaction != 5 &&
            (action == 'C' ? CanCapture(s) : s.Stamina >= Actions[Codes.IndexOf(action)][0]);

        bool Eligible(State before, State after) =>
            after.Reaction != 5 && CanOpen(Before ? before : after);

        // Enumerate fixed plans ending in C and all basic-only plans.
        // Open does not change the state deltas, so carry the probability mass
        // that has not opened yet instead of duplicating every branch.
        sealed class Node
        {
            public Rates Rate;
            public Node[] Children;
            public Node(string order, List<Rates> results)
            {
                Rate = new Rates { Order = order };
                results.Add(Rate);
                if (order.Length == 5 || order.EndsWith("C", StringComparison.Ordinal)) return;
                Children = new Node[5];
                for (int i = 0; i < 5; i++) Children[i] = new Node(order + Codes[i], results);
            }
        }

        public List<Rates> Search(uint seed)
        {
            var results = new List<Rates>();
            var root = new Node("", results);
            Visit(root, Start, 1, 1);
            // Earlier first openings count even if a later action cannot be played.
            Accumulate(root, 0);
            results.RemoveAt(0);
            foreach (var row in results) {
                // Summing many disjoint branches can round a certain event above 1.
                row.Reached = Math.Min(1, row.Reached);
                row.Open = Math.Min(1, row.Open);
                row.Capture = Math.Min(1, row.Capture);
                row.Together = Math.Min(1, row.Together);
                if (row.Order.EndsWith("C", StringComparison.Ordinal))
                    row.SeedTogether = Play(row.Order, seed).Exists(step => step.Special == "capture_and_open");
            }
            return results;
        }

        static void Accumulate(Node node, double earlier)
        {
            node.Rate.Open += earlier;
            if (node.Children != null)
                foreach (var child in node.Children) Accumulate(child, node.Rate.Open);
        }

        void Visit(Node node, State s, double mass, double unopened)
        {
            for (int i = 0; i < 5; i++) {
                char action = Codes[i];
                if (!Allowed(s, action)) continue;
                var child = node.Children[i];
                var row = child.Rate;
                row.Reached += mass;
                if (action == 'C') row.Capture += mass;
                var weights = Weights(action, s);
                double total = Total(weights);
                for (int r = 0; r < 6; r++) {
                    if (weights[r] == 0) continue;
                    double p = weights[r] / total;
                    var after = Advance(s, action, r);
                    double first = Eligible(s, after) ? unopened * Chance / 100.0 : 0;
                    row.Open += p * first;
                    if (action == 'C') row.Together += p * first;
                    if (child.Children != null && after.Stamina > 0 && r != 5)
                        Visit(child, after, mass * p, (unopened - first) * p);
                }
            }
        }

        static int Roll(ref uint seed, int range)
        {
            seed = unchecked(1664525u * seed + 1013904223u);
            return (int)(((ulong)seed * (uint)range) >> 32);
        }

        // Use a fixed, evenly dispersed seed set for paired comparisons.
        public Sample Measure(string order, int count)
        {
            var result = new Sample { Count = count };
            for (int i = 0; i < count; i++) {
                uint seed = unchecked((uint)i * 2654435761u);
                foreach (var step in Play(order, seed)) {
                    if (step.Special == "capture_heart" || step.Special == "capture_and_open") result.Capture++;
                    if (step.Special == "open_heart" || step.Special == "capture_and_open") result.Open++;
                    if (step.Special == "capture_and_open") {
                        result.Together++;
                        result.ExampleSeed ??= seed;
                    }
                }
            }
            return result;
        }

        public List<Step> Play(string order, uint seed, Func<Step, bool> stop = null)
        {
            return PlayPolicy(8, Math.Min(5, order.Length), seed, (state, index) => order[index], stop);
        }

        public List<Step> PlayPolicy(int stamina, int limit, uint seed,
            Func<State,int,char> choose, Func<Step,bool> stop)
        {
            var s = Start;
            s.Stamina = stamina;
            var steps = new List<Step>();
            while (steps.Count < limit) {
                char action = choose(s, steps.Count);
                if (action == '-' || !Allowed(s, action)) break;
                var weights = Weights(action, s);
                int draw = Roll(ref seed, Total(weights));
                int r = 0;
                while (draw >= weights[r]) draw -= weights[r++];
                var after = Advance(s, action, r);
                int? openRoll = Eligible(s, after) ? Roll(ref seed, 100) : (int?)null;
                bool opened = openRoll < Chance;
                after.Opened |= opened;
                steps.Add(new Step {
                    Turn = steps.Count + 1, Action = ActionIds[Codes.IndexOf(action)], Reaction = ReactionIds[r],
                    Special = action == 'C' ? (opened ? "capture_and_open" : "capture_heart")
                        : (opened ? "open_heart" : ""),
                    After = after, Seed = seed, OpenRoll = openRoll
                });
                s = after;
                if (stop != null && stop(steps[steps.Count - 1])) break;
            }
            return steps;
        }
    }
}

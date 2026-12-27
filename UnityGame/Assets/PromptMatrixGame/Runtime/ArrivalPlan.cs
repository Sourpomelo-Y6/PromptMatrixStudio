using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class ManualFloor
    {
        internal ManualFloor WithPlan(ArrivalPlan plan, string[] roster, IEnumerable<string> staff = null,
            ServicePolicy? policy = null)
        {
            if (!guests.SequenceEqual(roster) || ClosingTime != 20 || storage != null)
                throw new System.IO.InvalidDataException("来店予定と営業条件が一致しません。");
            return plan.Open(staff ?? employees, start, seed, SeatCount, capacity, interactionOrder, matches, policy ?? Policy);
        }
    }

    internal enum ArrivalKind { Normal, Quiet, Early, Late, Busy }

    internal sealed class ArrivalBlock
    {
        private readonly ArrivalKind[] days = new ArrivalKind[10];
        public int FirstDay { get; }
        public IReadOnlyList<ArrivalKind> Days { get; }
        private readonly uint seed;

        public ArrivalBlock(uint seed) : this(seed, null) { }

        public ArrivalBlock Next() => new ArrivalBlock(seed, this);

        private ArrivalBlock(uint seed, ArrivalBlock previous)
        {
            this.seed = seed;
            FirstDay = previous == null ? 1 : checked(previous.FirstDay + 10);
            Days = Array.AsReadOnly(days);
            // Local, version-stable sequence independent of gameplay and System.Random.
            uint state = unchecked(seed + (uint)(FirstDay / 10) * 0x9E3779B9u);
            var remaining = new[] { 4, 1, 2, 2, 1 };
            var first = previous == null;
            if (first) remaining[(int)ArrivalKind.Normal]--;
            if (!Fill(first ? 1 : 0, previous?.days[8] ?? ArrivalKind.Normal,
                previous?.days[9] ?? ArrivalKind.Normal))
                throw new InvalidOperationException("来店日の構成を決定できません。");

            bool Fill(int index, ArrivalKind before, ArrivalKind last)
            {
                if (index == days.Length) return true;
                var order = new[] { ArrivalKind.Normal, ArrivalKind.Quiet, ArrivalKind.Early,
                    ArrivalKind.Late, ArrivalKind.Busy };
                for (int i = order.Length - 1; i > 0; i--)
                {
                    state = unchecked(state * 1664525u + 1013904223u);
                    int j = (int)(((ulong)state * (uint)(i + 1)) >> 32);
                    (order[i], order[j]) = (order[j], order[i]);
                }
                foreach (var kind in order)
                {
                    if (remaining[(int)kind] == 0 ||
                        (kind == last && (kind == ArrivalKind.Early || kind == ArrivalKind.Late)) ||
                        (Peak(kind) && Peak(last) && Peak(before))) continue;
                    days[index] = kind;
                    remaining[(int)kind]--;
                    if (Fill(index + 1, last, kind)) return true;
                    remaining[(int)kind]++;
                }
                return false;
            }
        }

        private static bool Peak(ArrivalKind k) =>
            k == ArrivalKind.Early || k == ArrivalKind.Late || k == ArrivalKind.Busy;

        // Without a history the stage 11-C control keeps the original roster cycle.
        public ArrivalPlan Plan(OpeningConditions morning, IEnumerable<string> roster,
            IReadOnlyList<DailyResult> history = null, bool weighted = true)
        {
            int index = morning.Day - FirstDay;
            if (index < 0 || index >= days.Length) throw new ArgumentOutOfRangeException(nameof(morning));
            var selection = history == null ? null : new ReturnSelection(seed, morning, history, weighted);
            return new ArrivalPlan(morning.Day, days[index], roster, morning.Preferred, selection);
        }
    }

    internal sealed class ReturnSelection
    {
        private readonly HashSet<string> satisfied = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> met = new HashSet<string>(StringComparer.Ordinal);
        private readonly OpeningConditions morning;
        private readonly uint initial;
        private readonly bool weighted;

        internal ReturnSelection(uint seed, OpeningConditions morning, IReadOnlyList<DailyResult> history,
            bool weighted = true)
        {
            if (history.Count != morning.Day - 1) throw new ArgumentException(nameof(history));
            this.morning = morning;
            this.weighted = weighted;
            // Mix adjacent business seeds before the first slot as well as subsequent draws.
            uint key = unchecked((seed ^ 0xA511E9B3u) + (uint)morning.Day * 0x9E3779B9u);
            key = unchecked((key ^ (key >> 16)) * 0x85EBCA6Bu);
            key = unchecked((key ^ (key >> 13)) * 0xC2B2AE35u);
            initial = key ^ (key >> 16);
            for (int i = Math.Max(0, history.Count - 7); i < history.Count; i++)
            {
                foreach (var visit in history[i].Visits)
                {
                    if (visit.Status != VisitStatus.Completed ||
                        !(visit.Satisfaction >= ServiceRecords.SatisfactionThreshold)) continue;
                    satisfied.Add(visit.Guest);
                    if (visit.PreferredEmployee != null && visit.PreferredEmployee == visit.Employee)
                        met.Add(visit.Guest);
                }
            }
        }

        internal int Weight(string guest) => !weighted ? 10 : 10 +
            (satisfied.Contains(guest) ? 2 : 0) + (morning.RegularSince(guest).HasValue ? 3 : 0) +
            (met.Contains(guest) ? 1 : 0);

        internal void Fill(string[] roster, string[] slots)
        {
            if (roster.Distinct(StringComparer.Ordinal).Count() != roster.Length)
                throw new ArgumentException("客IDが重複しています。");
            var weights = roster.Select(Weight).ToArray();
            var regular = roster.Select(g => morning.RegularSince(g).HasValue).ToArray();
            bool mixed = regular.Any(x => x) && regular.Any(x => !x);
            var eligible = new int[roster.Length];
            uint state = initial;
            for (int i = 0; i < slots.Length; i++)
            {
                string skip = roster.Length > 1 && i >= 2 && slots[i-1] == slots[i-2] ? slots[i-1] : null;
                int total = 0;
                for (int j = 0; j < roster.Length; j++)
                {
                    eligible[j] = roster[j] == skip || (i == 0 && mixed && regular[j]) ? 0 : weights[j];
                    total = checked(total + eligible[j]);
                }
                // One draw per slot, independent of the block order and service RNG.
                state = unchecked(state * 1664525u + 1013904223u);
                int pick = (int)(((ulong)state * (uint)total) >> 32);
                for (int j = 0; j < roster.Length; j++)
                {
                    pick -= eligible[j];
                    if (pick >= 0) continue;
                    slots[i] = roster[j];
                    break;
                }
            }
        }
    }

    internal sealed class ArrivalPlan
    {
        public int Day { get; }
        public ArrivalKind Kind { get; }
        public IReadOnlyList<int> Times { get; }
        public IReadOnlyList<string> Guests { get; }
        public IReadOnlyList<string> PreferredEmployees { get; }
        public string Outlook { get; }
        private string Pattern { get; }
        public string RegularBand { get; }
        public bool PreferenceOverlap { get; }

        // The existing floor copies both sequences. No shared mutable queue or RNG.
        public ManualFloor Open(IEnumerable<string> staff,
            Func<string, string, string, uint, NormalPlaySessionV3> start, uint daySeed,
            int seats, int capacity, string[] interactions, Func<string, string, bool> affinity,
            ServicePolicy policy = ServicePolicy.Standard)
            => new ManualFloor(staff, Guests, start, daySeed, seats, capacity: capacity,
                schedule: Times.ToArray(), interactions: interactions, affinity: affinity, policy: policy);

        internal ArrivalPlan(int day, ArrivalKind kind, IEnumerable<string> roster, Func<string,string> preferred,
            ReturnSelection selection = null)
        {
            Day = day;
            Kind = kind;
            var ids = roster.ToArray();
            if (day < 1 || ids.Length == 0 || ids.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("営業日または客名簿が不正です。");
            (int[] times, string band, string pattern) = kind switch
            {
                ArrivalKind.Normal => (new[] { 0, 0, 3, 5, 8, 10, 13, 16 }, "7～8人", "分散"),
                ArrivalKind.Quiet => (new[] { 0, 4, 8, 12, 16 }, "4～6人", "少なめ"),
                ArrivalKind.Early => (new[] { 0, 0, 1, 1, 5, 6, 7 }, "7～8人", "前半に集中"),
                ArrivalKind.Late => (new[] { 0, 0, 1, 1, 8, 9, 10 }, "7～8人", "後半に第2波"),
                ArrivalKind.Busy => (new[] { 0, 0, 3, 5, 8, 9, 10, 11, 13, 16 }, "9～10人", "終日多め"),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            Pattern = pattern;
            Outlook = band + "・" + pattern;
            Times = Array.AsReadOnly(times);
            var guests = new string[times.Length];
            selection?.Fill(ids, guests);
            if (selection == null)
                for (int i = 0; i < guests.Length; i++) guests[i] = ids[i % ids.Length];
            Guests = Array.AsReadOnly(guests);
            PreferredEmployees = Array.AsReadOnly(guests.Select(preferred).ToArray());
            (RegularBand, PreferenceOverlap) = Summarize(Times, PreferredEmployees);
        }

        // Merged demand retains the natural pattern even when staffing switches to Busy.
        internal ArrivalPlan(ArrivalPlan natural, int[] times, string[] guests, string[] preferences)
        {
            Day = natural.Day;
            Kind = natural.Kind;
            Times = Array.AsReadOnly(times);
            Guests = Array.AsReadOnly(guests);
            PreferredEmployees = Array.AsReadOnly(preferences);
            (RegularBand, PreferenceOverlap) = Summarize(Times, PreferredEmployees);
            int lower = Math.Min(14, times.Length - (times.Length % 2 == 0 ? 1 : 0));
            Pattern = natural.Pattern;
            Outlook = $"{lower}～{lower + 1}人・自然来店は{Pattern}";
        }

        private static (string, bool) Summarize(IReadOnlyList<int> times, IReadOnlyList<string> preferences)
        {
            var last = new Dictionary<string, int>(StringComparer.Ordinal);
            int regulars = 0;
            bool overlap = false;
            for (int i = 0; i < times.Count; i++)
            {
                string employee = preferences[i];
                if (employee == null) continue;
                regulars++;
                if (last.TryGetValue(employee, out int time) && times[i] - time < 4)
                    overlap = true;
                last[employee] = times[i];
            }
            return (regulars == 0 ? "0件" : regulars <= 2 ? "1～2件" :
                regulars <= 4 ? "3～4件" : "5件以上", overlap);
        }
    }
}

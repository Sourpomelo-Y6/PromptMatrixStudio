using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class ManualFloor
    {
        internal ManualFloor WithPlan(ArrivalPlan plan, string[] roster)
        {
            if (!guests.SequenceEqual(roster) || ClosingTime != 20 || storage != null)
                throw new System.IO.InvalidDataException("来店予定と営業条件が一致しません。");
            return plan.Open(employees, start, seed, SeatCount, capacity, interactionOrder, matches);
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

        public ArrivalPlan Plan(OpeningConditions morning, IEnumerable<string> roster)
        {
            int index = morning.Day - FirstDay;
            if (index < 0 || index >= days.Length) throw new ArgumentOutOfRangeException(nameof(morning));
            return new ArrivalPlan(morning.Day, days[index], roster, morning.Preferred);
        }
    }

    internal sealed class ArrivalPlan
    {
        public int Day { get; }
        public ArrivalKind Kind { get; }
        public IReadOnlyList<int> Times { get; }
        public IReadOnlyList<string> Guests { get; }
        public string Outlook { get; }
        public string RegularBand { get; }
        public bool PreferenceOverlap { get; }

        // The existing floor copies both sequences. No shared mutable queue or RNG.
        public ManualFloor Open(IEnumerable<string> staff,
            Func<string, string, string, uint, NormalPlaySessionV3> start, uint daySeed,
            int seats, int capacity, string[] interactions, Func<string, string, bool> affinity)
            => new ManualFloor(staff, Guests, start, daySeed, seats, capacity: capacity,
                schedule: Times.ToArray(), interactions: interactions, affinity: affinity);

        internal ArrivalPlan(int day, ArrivalKind kind, IEnumerable<string> roster, Func<string,string> preferred)
        {
            Day = day;
            Kind = kind;
            var ids = roster.ToArray();
            if (day < 1 || ids.Length == 0 || ids.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("営業日または客名簿が不正です。");
            (int[] times, string outlook) = kind switch
            {
                ArrivalKind.Normal => (new[] { 0, 0, 3, 5, 8, 10, 13, 16 }, "7～8人・分散"),
                ArrivalKind.Quiet => (new[] { 0, 4, 8, 12, 16 }, "4～6人・少なめ"),
                ArrivalKind.Early => (new[] { 0, 0, 1, 1, 5, 6, 7 }, "7～8人・前半に集中"),
                ArrivalKind.Late => (new[] { 0, 0, 1, 1, 8, 9, 10 }, "7～8人・後半に第2波"),
                ArrivalKind.Busy => (new[] { 0, 0, 3, 5, 8, 9, 10, 11, 13, 16 }, "9～10人・終日多め"),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            Outlook = outlook;
            Times = Array.AsReadOnly(times);
            var guests = new string[times.Length];
            var last = new Dictionary<string, int>(StringComparer.Ordinal);
            int regulars = 0;
            for (int i = 0; i < times.Length; i++)
            {
                guests[i] = ids[i % ids.Length];
                string employee = preferred(guests[i]);
                if (employee == null) continue;
                regulars++;
                if (last.TryGetValue(employee, out int time) && times[i] - time < 4)
                    PreferenceOverlap = true;
                last[employee] = times[i];
            }
            Guests = Array.AsReadOnly(guests);
            RegularBand = regulars == 0 ? "0件" : regulars <= 2 ? "1～2件" :
                regulars <= 4 ? "3～4件" : "5件以上";
        }
    }
}

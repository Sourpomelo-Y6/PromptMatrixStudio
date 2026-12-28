using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    // The feature table is frozen at the start of a business and shared between mornings.
    internal sealed class CustomerDay : ICustomerDay, IVisitHistory
    {
        private readonly Dictionary<(string Employee, string Guest), CustomerAffinity> table;
        private readonly Dictionary<string, string[]> traits;
        private readonly Dictionary<string, CustomerPreferences> preferences;
        // Only the first three visits matter. This snapshot is fixed throughout the day.
        private readonly Dictionary<string, int> priorVisits;
        public int PreviousVisits(string guest) => priorVisits.TryGetValue(guest, out int count) ? count : 0;
        public bool IsRegular(string guest) => Morning.RegularSince(guest).HasValue;
        public CustomerMorning Morning { get; }
        public int GuestCount => preferences.Count;
        public int Day => Morning.Day;
        public string Preferred(string guest) => Morning.Preferred(guest);
        public int Completed(string employee) => Morning.Completed(employee);

        public CustomerDay(IReadOnlyDictionary<string, string[]> staff, IReadOnlyDictionary<string, string[]> guests)
        {
            priorVisits = new Dictionary<string, int>(StringComparer.Ordinal);
            Morning = new CustomerMorning();
            table = new Dictionary<(string, string), CustomerAffinity>();
            traits = staff.ToDictionary(p => p.Key,
                p => p.Value.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
            preferences = guests.ToDictionary(p => p.Key, p => new CustomerPreferences(p.Value), StringComparer.Ordinal);
            foreach (var guest in preferences)
                foreach (var employee in traits)
                    table.Add((employee.Key, guest.Key), guest.Value.Evaluate(employee.Value));
        }

        public void WriteDefinition(System.IO.BinaryWriter writer, string[] employees, string[] guests)
        {
            void WriteIds(string id, IReadOnlyList<string> ids)
            {
                writer.Write(id);
                writer.Write(ids.Count);
                foreach (var feature in ids) writer.Write(feature);
            }
            writer.Write((byte)1); // Affinity scoring and preference rules.
            writer.Write(employees.Length);
            foreach (var id in employees)
            {
                if (!traits.TryGetValue(id, out var ids)) throw new ArgumentException(nameof(employees));
                WriteIds(id, ids);
            }
            writer.Write(guests.Length);
            foreach (var id in guests)
            {
                if (!preferences.TryGetValue(id, out var likes)) throw new ArgumentException(nameof(guests));
                WriteIds(id, likes.Features);
            }
        }

        private CustomerDay(CustomerDay previous, DailyResult result)
        {
            table = previous.table;
            traits = previous.traits;
            preferences = previous.preferences;
            Morning = previous.Morning.Next(result);
            priorVisits = new Dictionary<string, int>(previous.priorVisits, StringComparer.Ordinal);
            foreach (var visit in result.Visits)
                priorVisits[visit.Guest] = Math.Min(3, PreviousVisits(visit.Guest) + 1);
        }

        public CustomerAffinity Details(string employee, string guest) =>
            table.TryGetValue((employee, guest), out var match) ? match :
                throw new ArgumentException("担当または顧客の相性情報がありません。");
        public (int Stars, int Points) Affinity(string employee, string guest)
        {
            var match = Details(employee, guest);
            return (match.Stars, match.Points);
        }
        public ICustomerDay Next(DailyResult result) => new CustomerDay(this, result);
    }

    internal sealed class CustomerPreferences
    {
        public IReadOnlyList<string> Features { get; }
        public string Priority => Features.Count == 0 ? null : Features[0];

        public CustomerPreferences(IEnumerable<string> preferred)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ordered = new List<string>();
            foreach (var id in preferred)
            {
                if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(nameof(preferred));
                if (seen.Add(id)) ordered.Add(id);
            }
            Features = ordered.AsReadOnly();
        }

        public CustomerAffinity Evaluate(IEnumerable<string> features)
        {
            var staff = new HashSet<string>(features, StringComparer.Ordinal);
            return new CustomerAffinity(Priority != null && staff.Contains(Priority),
                Array.AsReadOnly(Features.Skip(1).Where(staff.Contains).ToArray()));
        }
    }

    internal sealed class CustomerAffinity
    {
        public bool PriorityMatch { get; }
        public IReadOnlyList<string> OrdinaryMatches { get; }
        public int Stars => PriorityMatch ? (OrdinaryMatches.Count > 0 ? 3 : 2)
            : Math.Min(2, OrdinaryMatches.Count);
        public bool Matches => Stars > 0;
        public int Points => Stars switch { 0 => 0, 1 => 3, 2 => 5, _ => 8 };

        internal CustomerAffinity(bool priority, IReadOnlyList<string> ordinary)
        {
            PriorityMatch = priority;
            OrdinaryMatches = ordinary;
        }
    }

    // Bit zero is yesterday. Shifting on every posted day also ages absent pairs.
    internal readonly struct PreferenceRecord
    {
        private readonly uint window;
        public int Days { get; }
        public int Last { get; }
        public int Recent { get; }
        public int Score => Math.Min(10, Days) + 2 * Recent;

        private PreferenceRecord(uint bits, int days, int last, int recent)
        {
            window = bits;
            Days = days;
            Last = last;
            Recent = recent;
        }

        internal PreferenceRecord Next(int day, bool satisfied)
        {
            int added = satisfied ? 1 : 0;
            int expired = (int)(window >> 29);
            uint bits = ((window << 1) & ((1u << 30) - 1)) | (uint)added;
            return new PreferenceRecord(bits, Days + added, satisfied ? day : Last, Recent + added - expired);
        }
    }

    // Immutable morning snapshot. Publish the returned snapshot only after settlement succeeds.
    internal sealed class CustomerMorning
    {
        private readonly Dictionary<string, int> completed = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, (int Days, int? Since)> guests =
            new Dictionary<string, (int, int?)>(StringComparer.Ordinal);
        private readonly Dictionary<(string Guest, string Employee), PreferenceRecord> pairs =
            new Dictionary<(string, string), PreferenceRecord>();
        private readonly Dictionary<string, string> picks = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Day { get; private set; } = 1;
        public int Completed(string employee) => completed.TryGetValue(employee, out var n) ? n : 0;
        public int SatisfiedDays(string guest) => guests.TryGetValue(guest, out var g) ? g.Days : 0;
        public int? RegularSince(string guest) => guests.TryGetValue(guest, out var g) ? g.Since : null;
        public string Preferred(string guest) => picks.TryGetValue(guest, out var id) ? id : null;
        public PreferenceRecord Record(string guest, string employee) =>
            pairs.TryGetValue((guest, employee), out var record) ? record : default;

        public CustomerMorning Next(DailyResult result) => Next(result.Day,
            result.Visits.Where(v => v.Status == VisitStatus.Completed)
                .Select(v => (v.Guest, v.Employee, v.Satisfaction.Value)));

        internal CustomerMorning Next(int day, IEnumerable<(string Guest, string Employee, int Satisfaction)> receipts)
        {
            if (day != Day) throw new InvalidOperationException("営業日が一致しません。");
            var next = new CustomerMorning { Day = checked(day + 1) };
            foreach (var entry in completed) next.completed.Add(entry.Key, entry.Value);
            foreach (var entry in guests) next.guests.Add(entry.Key, entry.Value);

            foreach (var (guest, employee, satisfaction) in receipts)
            {
                if (string.IsNullOrWhiteSpace(guest) || string.IsNullOrWhiteSpace(employee) ||
                    satisfaction < 0 || satisfaction > 100) throw new ArgumentException(nameof(receipts));
                next.completed[employee] = checked(next.Completed(employee) + 1);
                if (satisfaction < ServiceRecords.SatisfactionThreshold) continue;
                int count = SatisfiedDays(guest) + 1; // Always read yesterday, even on repeat visits.
                next.guests[guest] = (count, count == OpeningConditions.RegularAt ? day : RegularSince(guest));
                next.pairs[(guest, employee)] = Record(guest, employee).Next(day, true);
            }
            foreach (var entry in pairs)
                if (!next.pairs.ContainsKey(entry.Key))
                    next.pairs.Add(entry.Key, entry.Value.Next(day, false));

            foreach (var group in next.pairs.GroupBy(p => p.Key.Guest, StringComparer.Ordinal))
            {
                string guest = group.Key;
                if (next.RegularSince(guest) == null) continue;
                var best = group.OrderByDescending(p => p.Value.Score).ThenByDescending(p => p.Value.Last)
                    .ThenBy(p => p.Key.Employee, StringComparer.Ordinal).First();
                string current = Preferred(guest);
                next.picks[guest] = current != null && best.Value.Score - next.Record(guest, current).Score < 4
                    ? current : best.Key.Employee;
            }
            return next;
        }
    }
}

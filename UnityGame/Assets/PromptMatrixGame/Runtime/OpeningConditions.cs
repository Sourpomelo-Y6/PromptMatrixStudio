using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class ManualFloor
    {
        // Null for legacy businesses and standalone floors. Detached replay copies this immutable reference.
        internal OpeningConditions Opening { get; private set; }

        internal void SetOpening(OpeningConditions opening, int ruleVersion)
        {
            if (Revision != 0 || Opening != null) throw new InvalidOperationException();
            Opening = opening;
            CustomerSeating = opening.Customers;
            if (ruleVersion >= OpeningConditions.Growth) IsSkilled = opening.Skilled;
            if (ruleVersion >= OpeningConditions.Regulars) Preferred = opening.Preferred;
        }
    }

    internal sealed class OpeningConditions
    {
        public const int RecordsOnly = 1;
        public const int Growth = 2;
        public const int Regulars = 3;
        public const int RuleVersion = Regulars;
        public const int StartDay = 1;
        private const int SkilledAt = 3;
        internal const int RegularAt = 3;
        private readonly HashSet<(string Employee, string Interaction)> skills =
            new HashSet<(string, string)>();
        private readonly Dictionary<string, (int Since, string Employee)> regulars =
            new Dictionary<string, (int, string)>(StringComparer.Ordinal);

        public int Day { get; }
        internal ICustomerDay Customers { get; private set; }
        public bool Skilled(string employee, string interaction) => skills.Contains((employee, interaction));
        public string Preferred(string guest) => regulars.TryGetValue(guest, out var r) ? r.Employee : null;
        public int? RegularSince(string guest) => regulars.TryGetValue(guest, out var r) ? r.Since : (int?)null;

        private OpeningConditions(int day) { Day = day; }

        // Only posted days are appended. A failed morning save may request the same day again.
        internal sealed class Progress
        {
            private int through;
            private readonly Dictionary<(string, string), int> proficiency = new Dictionary<(string, string), int>();
            private readonly Dictionary<string, Attendance> guests = new Dictionary<string, Attendance>();
            private readonly Dictionary<(string, string), Attendance> pairs = new Dictionary<(string, string), Attendance>();

            private sealed class Attendance
            {
                public int Count, Last, Since;
                public void Visit(int day)
                {
                    if (Last == day) return;
                    Last = day;
                    if (++Count == RegularAt) Since = day;
                }
            }

            internal OpeningConditions Next(IReadOnlyList<DailyResult> history, ICustomerDay customers = null)
            {
                if (customers != null && customers.Day != history.Count + 1)
                    throw new InvalidOperationException("営業日と顧客履歴が一致しません。");
                while (through < history.Count)
                {
                    var day = history[through];
                    if (day.Day != through + 1) throw new InvalidOperationException();
                    foreach (var v in day.Visits)
                    {
                        if (v.Status != VisitStatus.Completed || !(v.Satisfaction >= ServiceRecords.SatisfactionThreshold)) continue;
                        if (v.MainInteraction != null)
                        {
                            var skill = (v.Employee, v.MainInteraction);
                            proficiency.TryGetValue(skill, out int count);
                            proficiency[skill] = count + 1;
                        }
                        if (!guests.TryGetValue(v.Guest, out var guest)) guests[v.Guest] = guest = new Attendance();
                        var key = (v.Employee, v.Guest);
                        if (!pairs.TryGetValue(key, out var pair)) pairs[key] = pair = new Attendance();
                        guest.Visit(day.Day);
                        pair.Visit(day.Day);
                    }
                    through++;
                }

                var next = new OpeningConditions(through + 1) { Customers = customers };
                foreach (var skill in proficiency)
                    if (skill.Value >= SkilledAt) next.skills.Add(skill.Key);
                foreach (var entry in pairs)
                {
                    var (employee, guest) = entry.Key;
                    int since = guests[guest].Since;
                    if (since == 0) continue;
                    if (customers != null)
                    {
                        next.regulars[guest] = (since, customers.Preferred(guest));
                        continue;
                    }
                    if (next.regulars.TryGetValue(guest, out var current))
                    {
                        var best = pairs[(current.Employee, guest)];
                        var candidate = entry.Value;
                        if (candidate.Count < best.Count || candidate.Count == best.Count &&
                            (candidate.Last < best.Last || candidate.Last == best.Last &&
                            string.CompareOrdinal(employee, current.Employee) >= 0)) continue;
                    }
                    next.regulars[guest] = (since, employee);
                }
                return next;
            }
        }

        internal OpeningConditions(ServiceRecords records)
        {
            Day = records.ThroughDay + 1;
            foreach (var employee in records.Employees)
                foreach (var skill in employee.Value.Proficiency)
                    if (skill.Value >= SkilledAt) skills.Add((employee.Key, skill.Key));

            foreach (var group in records.Pairs.GroupBy(p => p.Key.Guest))
            {
                var days = records.Guests[group.Key].SatisfiedDays;
                if (days.Count < RegularAt) continue;
                var best = group.OrderByDescending(p => p.Value.SatisfiedDays.Count)
                    .ThenByDescending(p => p.Value.SatisfiedDays.LastOrDefault())
                    .ThenBy(p => p.Key.Employee, StringComparer.Ordinal).First();
                regulars.Add(group.Key, (days[RegularAt - 1], best.Key.Employee));
            }
        }

        // Only the active morning needs the rolling customer state.
        internal OpeningConditions Archive()
        {
            var copy = (OpeningConditions)MemberwiseClone();
            copy.Customers = null;
            return copy;
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Day);
            w.Write(skills.Count);
            foreach (var skill in skills.OrderBy(s => s.Employee, StringComparer.Ordinal)
                .ThenBy(s => s.Interaction, StringComparer.Ordinal))
            {
                w.Write(skill.Employee);
                w.Write(skill.Interaction);
            }
            w.Write(regulars.Count);
            foreach (var item in regulars.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                w.Write(item.Key);
                w.Write(item.Value.Since);
                w.Write(item.Value.Employee);
            }
        }
    }
}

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
        private const int RegularAt = 3;
        private readonly HashSet<(string Employee, string Interaction)> skills =
            new HashSet<(string, string)>();
        private readonly Dictionary<string, (int Since, string Employee)> regulars =
            new Dictionary<string, (int, string)>(StringComparer.Ordinal);

        public int Day { get; }
        public bool Skilled(string employee, string interaction) => skills.Contains((employee, interaction));
        public string Preferred(string guest) => regulars.TryGetValue(guest, out var r) ? r.Employee : null;
        public int? RegularSince(string guest) => regulars.TryGetValue(guest, out var r) ? r.Since : (int?)null;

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

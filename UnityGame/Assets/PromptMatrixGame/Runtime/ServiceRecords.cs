using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    // A read-only projection of one business, through the selected posted day.
    internal sealed class ServiceRecords
    {
        public const int SatisfactionThreshold = 70;
        public int ThroughDay { get; }
        public int PreferenceRequests { get; }
        public int PreferencesMet { get; }
        public IReadOnlyDictionary<PreferenceFallback, int> Substitutions { get; }
        public int Recommendations { get; }
        public int AcceptedRecommendations { get; }
        public IReadOnlyDictionary<string, Totals> Employees { get; }
        public IReadOnlyDictionary<string, Totals> Guests { get; }
        public IReadOnlyDictionary<(string Employee, string Guest), Totals> Pairs { get; }

        internal sealed class Totals
        {
            public int Completed { get; }
            public long Sales { get; }
            public int Satisfied { get; }
            public IReadOnlyList<int> SatisfiedDays { get; }
            public IReadOnlyDictionary<string, int> ActionCounts { get; }
            public IReadOnlyDictionary<string, int> Proficiency { get; }

            internal Totals(IEnumerable<(int Day, DailyVisit Visit)> entries)
            {
                var satisfied = entries.Where(e => e.Visit.Satisfaction >= SatisfactionThreshold).ToArray();
                Completed = entries.Count();
                Sales = entries.Sum(e => (long)e.Visit.Paid.Value);
                Satisfied = satisfied.Length;
                SatisfiedDays = Array.AsReadOnly(satisfied.Select(e => e.Day).Distinct().OrderBy(d => d).ToArray());
                ActionCounts = new ReadOnlyDictionary<string, int>(entries.SelectMany(e => e.Visit.Actions)
                    .GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.Sum(a => a.Count)));
                Proficiency = new ReadOnlyDictionary<string, int>(satisfied.Select(e => e.Visit.MainInteraction)
                    .Where(id => id != null).GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count()));
            }
        }

        public ServiceRecords(IReadOnlyList<DailyResult> history, int throughDay)
        {
            if (throughDay < 0 || throughDay > history.Count)
                throw new ArgumentOutOfRangeException(nameof(throughDay));
            ThroughDay = throughDay;
            var entries = new List<(int Day, DailyVisit Visit)>();
            for (int i = 0; i < throughDay; i++)
            {
                var day = history[i];
                if (day.Day != i + 1) throw new InvalidOperationException("営業日の順序が不正です。");
                foreach (var visit in day.Visits)
                    if (visit.Status == VisitStatus.Completed) entries.Add((day.Day, visit));
            }

            IReadOnlyDictionary<TKey, Totals> Index<TKey>(Func<DailyVisit, TKey> key) =>
                new ReadOnlyDictionary<TKey, Totals>(entries.GroupBy(e => key(e.Visit))
                    .ToDictionary(g => g.Key, g => new Totals(g)));

            PreferenceRequests = entries.Count(e => e.Visit.PreferredEmployee != null);
            PreferencesMet = entries.Count(e => e.Visit.PreferredEmployee == e.Visit.Employee);
            Substitutions = new ReadOnlyDictionary<PreferenceFallback, int>(entries
                .Where(e => e.Visit.Fallback != PreferenceFallback.None)
                .GroupBy(e => e.Visit.Fallback).ToDictionary(g => g.Key, g => g.Count()));
            Recommendations = entries.Count(e => e.Visit.RecommendedEmployee != null);
            AcceptedRecommendations = entries.Count(e => e.Visit.RecommendedEmployee == e.Visit.Employee);
            Employees = Index(v => v.Employee);
            Guests = Index(v => v.Guest);
            Pairs = Index(v => (v.Employee, v.Guest));
        }
    }
}

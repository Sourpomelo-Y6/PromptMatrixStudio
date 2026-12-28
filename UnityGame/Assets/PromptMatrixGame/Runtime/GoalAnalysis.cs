using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class BusinessAnalysis
    {
        public GoalAnalysis Goals { get; private set; }
        public double? GoalSuccessRateChange => Current.Goals?.Total.SuccessRate - Previous?.Goals?.Total.SuccessRate;

        partial void AttachGoals(BusinessSave business)
        {
            Goals = new GoalAnalysis(business);
            Current.AttachGoals(Goals);
            Previous?.AttachGoals(Goals);
        }
    }

    internal sealed partial class PeriodSummary
    {
        private Lazy<GoalResults> goals;
        public GoalResults Goals => goals?.Value;

        internal void AttachGoals(GoalAnalysis analysis)
        {
            // Do not restrict a multi-day challenge to the selected arrival kind.
            goals = new Lazy<GoalResults>(() => analysis.Results(FirstDay, LastDay));
        }
    }

    internal sealed class GoalCounts
    {
        public int Achieved { get; }
        public int Missed { get; }
        public int Insufficient { get; }
        public int Abandoned { get; }
        public int Judged => Achieved + Missed;
        public double? SuccessRate => PeriodSummary.Ratio(Achieved, Judged);

        internal GoalCounts(IEnumerable<GoalAttempt> attempts)
        {
            foreach (var a in attempts)
            {
                switch (a.Status)
                {
                    case GoalStatus.Achieved: Achieved++; break;
                    case GoalStatus.Missed: Missed++; break;
                    case GoalStatus.Insufficient: Insufficient++; break;
                    case GoalStatus.Abandoned: Abandoned++; break;
                    default: throw new ArgumentException("Expected finished attempts.");
                }
            }
        }
    }

    internal sealed class GoalReview
    {
        private readonly Lazy<PeriodSummary> operations;
        public GoalAttempt Attempt { get; }
        public GoalRequirement? Requirement { get; }
        // Includes every settled day of the challenge, even before the report window.
        public PeriodSummary Operations => operations?.Value;

        internal GoalReview(BusinessSave business, GoalAttempt attempt)
        {
            Attempt = attempt;
            var p = attempt.Progress;
            if (p.Days == 0) return;
            if (attempt.Status != GoalStatus.Abandoned)
                Requirement = p.Requirement(attempt.Kind, attempt.Duration);
            int start = attempt.StartDay - 1;
            operations = new Lazy<PeriodSummary>(() => new PeriodSummary(business.History, business.Plans,
                start, start + p.Days, null, business));
        }
    }

    internal sealed class GoalResults
    {
        public IReadOnlyList<GoalReview> Reviews { get; }
        public GoalCounts Total { get; }
        public GoalCounts Short { get; }
        public GoalCounts Medium { get; }
        public IReadOnlyDictionary<GoalKind, GoalCounts> ByKind { get; }
        public IReadOnlyDictionary<Badge, int> Awards { get; }

        internal GoalResults(GoalReview[] reviews, Dictionary<Badge,int> awards)
        {
            Reviews = Array.AsReadOnly(reviews);
            Awards = new ReadOnlyDictionary<Badge,int>(awards);
            var rows = reviews.Select(r => r.Attempt).ToArray();
            Total = new GoalCounts(rows);
            Short = new GoalCounts(rows.Where(a => a.Duration == 7));
            Medium = new GoalCounts(rows.Where(a => a.Duration == 30));
            var kinds = rows.ToLookup(a => a.Kind);
            ByKind = new ReadOnlyDictionary<GoalKind, GoalCounts>(Enum.GetValues(typeof(GoalKind))
                .Cast<GoalKind>().ToDictionary(k => k, k => new GoalCounts(kinds[k])));
        }
    }

    internal sealed class ReputationReview
    {
        public GoalPeriod Basis { get; }
        public Reputation Scores { get; }
        public int NewGuests { get; }
        public int Cancelled { get; }
        public int Departures => Basis.Visits - Basis.Completed - Cancelled;
        public int UnmetRequests => Basis.Requests - Basis.Met;
        public double? MeanWait => PeriodSummary.Ratio(Basis.Wait, Basis.Completed);
        public int MissingVisits => Math.Max(0, 4 * Basis.Days - Basis.Visits);
        public int MissingCompletions => Math.Max(0, 3 * Basis.Days - Basis.Completed);
        public int MissingRequests => Math.Max(0, Basis.Days - Basis.Requests);

        internal ReputationReview(GoalPeriod period, int newGuests, int cancelled)
        {
            Basis = period;
            Scores = period.Scores;
            NewGuests = newGuests;
            Cancelled = cancelled;
        }
    }

    internal sealed class GoalAnalysis
    {
        private readonly BusinessSave business;
        private readonly int cutoff, count;
        private readonly IReadOnlyList<GoalAttempt> finished;
        private readonly Dictionary<Badge,int> awards;
        private readonly Lazy<GoalResults> lifetime;
        private readonly Lazy<IReadOnlyList<(GoalAttempt Best, int Wins)>> records;
        public GoalResults Lifetime => lifetime.Value;
        public IReadOnlyList<(GoalAttempt Best, int Wins)> Records => records.Value;
        public ReputationReview Current { get; }
        public ReputationReview Previous { get; }
        public int? QualityChange => Current.Scores.Quality - Previous?.Scores.Quality;
        public int? ComfortChange => Current.Scores.Comfort - Previous?.Scores.Comfort;
        public int? SupportChange => Current.Scores.Support - Previous?.Scores.Support;
        public int? PopularityChange => Current.Scores.Popularity - Previous?.Scores.Popularity;

        internal GoalAnalysis(BusinessSave business)
        {
            this.business = business;
            var g = business.Goals;
            cutoff = g.Day;
            // Finished entries are immutable and append-only. Freeze the high-water mark,
            // excluding pending morning abandonments until the day's successful settlement.
            finished = g.Finished;
            count = finished.Count;
            while (count > 0 && finished[count - 1].EndDay > cutoff) count--;
            awards = g.Unlocked.ToDictionary(p => p.Key, p => p.Value);
            int Cancelled(int end)
            {
                int total = 0;
                for (int i = Math.Max(0, end - 30); i < end; i++)
                    total += business.History[i].Count(VisitStatus.Cancelled);
                return total;
            }
            Current = new ReputationReview(g.Current, g.NewGuests(), Cancelled(cutoff));
            if (cutoff >= 60) Previous = new ReputationReview(g.Previous, g.NewGuests(true), Cancelled(cutoff - 30));
            lifetime = new Lazy<GoalResults>(() => Results(1, cutoff));
            records = new Lazy<IReadOnlyList<(GoalAttempt Best, int Wins)>>(() => Array.AsReadOnly(
                finished.Take(count).Where(a => a.Status == GoalStatus.Achieved)
                    .GroupBy(a => (a.Version, a.Kind, a.Duration, a.Progress.MaxSeats))
                    .Select(group => (group.Aggregate((best, a) => a.Beats(best) ? a : best), group.Count()))
                    .ToArray()));
        }

        internal GoalResults Results(int? first, int? last)
        {
            var rows = new List<GoalReview>();
            for (int i = count - 1; i >= 0; i--)
            {
                var a = finished[i];
                if (a.EndDay < first) break;
                if (a.EndDay <= last) rows.Add(new GoalReview(business, a));
            }
            return new GoalResults(rows.ToArray(), awards.Where(p => p.Value >= first && p.Value <= last)
                .ToDictionary(p => p.Key, p => p.Value));
        }
    }
}

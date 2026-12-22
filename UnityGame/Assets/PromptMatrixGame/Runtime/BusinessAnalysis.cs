using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    // History contains posted days only. Plans can include the next morning or a live day.
    internal sealed class BusinessAnalysis
    {
        public PeriodSummary Current { get; }
        public PeriodSummary Previous { get; }
        public long? NetChange => Current.Net - Previous?.Net;
        public long? SalesChange => Current.Sales - Previous?.Sales;
        public int? VisitChange => Current.Visits.Count - Previous?.Visits.Count;
        public int Window { get; }
        public ArrivalKind? Filter { get; }

        public BusinessAnalysis(BusinessSave business, int window, ArrivalKind? filter = null)
            : this(business.History, business.Plans, window, filter) { }

        internal BusinessAnalysis(IReadOnlyList<DailyResult> history, IReadOnlyList<ArrivalPlan> plans,
            int window, ArrivalKind? filter = null)
        {
            if (window != 7 && window != 30) throw new ArgumentOutOfRangeException(nameof(window));
            if (filter.HasValue && (plans.Count == 0 || !Enum.IsDefined(typeof(ArrivalKind), filter.Value)))
                throw new ArgumentException("営業日の型を指定できません。", nameof(filter));
            Window = window;
            Filter = filter;
            Current = new PeriodSummary(history, plans, Math.Max(0, history.Count - window), history.Count, filter);
            if (history.Count >= 2 * window)
                Previous = new PeriodSummary(history, plans, history.Count - 2 * window, history.Count - window, filter);
        }
    }

    internal sealed class PeriodSummary
    {
        public int? FirstDay { get; }
        public int? LastDay { get; }
        public IReadOnlyList<DailyResult> Days { get; }
        public IReadOnlyList<VisitDetail> Visits { get; }
        public IReadOnlyDictionary<string, EmployeeSummary> Employees { get; }
        public IReadOnlyDictionary<string, GuestSummary> Guests { get; }
        public long Sales { get; }
        public long BasicCosts => DailyLedger.BasicCost * Days.Count;
        public long Purchases { get; }
        public long Maintenance { get; }
        public long Personnel { get; }
        public long Expenses => BasicCosts + Purchases + Maintenance + Personnel;
        public long Net => Sales - Expenses;
        public int Completed { get; }
        public int Cancelled { get; }
        public int Full { get; }
        public int Timeout { get; }
        public int Closing { get; }
        public int Requests { get; }
        public int Met { get; }
        public int UnseatedRequests { get; }
        public double? AveragePayment => Ratio(Sales, Completed);
        public double? MatchRate => Ratio(Met, Requests);
        public double? DepartureRate => Ratio(Full + Timeout + Closing, Visits.Count);
        internal static double? Ratio(long value, int count) => count == 0 ? (double?)null : (double)value / count;

        internal PeriodSummary(IReadOnlyList<DailyResult> history, IReadOnlyList<ArrivalPlan> plans,
            int start, int end, ArrivalKind? filter)
        {
            // Apply the filter inside the calendar window, never extend the window to fill it.
            if (end > start)
            {
                FirstDay = start + 1;
                LastDay = end;
            }
            var days = new List<DailyResult>();
            var visits = new List<VisitDetail>();
            for (int i = start; i < end; i++)
            {
                var day = history[i];
                var plan = plans.Count == 0 ? null : plans[i];
                if (day.Day != i + 1 || (plan != null &&
                    (plan.Day != day.Day || plan.Guests.Count != day.Visits.Count)))
                    throw new InvalidOperationException("営業履歴の日付または件数が一致しません。");
                if (filter.HasValue && plan?.Kind != filter) continue;
                days.Add(day);
                for (int j = 0; j < day.Visits.Count; j++)
                    visits.Add(new VisitDetail(day, j, plan));
            }
            Days = days.AsReadOnly();
            Visits = visits.AsReadOnly();
            Sales = days.Sum(d => d.Sales);
            Purchases = days.Sum(d => d.Costs.Purchase);
            Maintenance = days.Sum(d => d.Costs.Maintenance);
            Personnel = days.Sum(d => d.Costs.Personnel);
            var completed = visits.Where(v => v.Receipt.Status == VisitStatus.Completed).ToArray();
            Completed = completed.Length;
            Cancelled = visits.Count(v => v.Receipt.Status == VisitStatus.Cancelled);
            Full = visits.Count(v => v.Receipt.Status == VisitStatus.Full);
            Timeout = visits.Count(v => v.Receipt.Status == VisitStatus.Timeout);
            Closing = visits.Count(v => v.Receipt.Status == VisitStatus.Closing);
            var requests = completed.Where(v => v.Receipt.PreferredEmployee != null).ToArray();
            Requests = requests.Length;
            Met = requests.Count(v => v.Receipt.PreferredEmployee == v.Receipt.Employee);
            var unseated = visits.Where(v => v.Receipt.Employee == null && v.MorningPreference != null).ToArray();
            UnseatedRequests = unseated.Length;
            var served = completed.ToLookup(v => v.Receipt.Employee, StringComparer.Ordinal);
            var requested = requests.ToLookup(v => v.Receipt.PreferredEmployee, StringComparer.Ordinal);
            var missed = unseated.ToLookup(v => v.MorningPreference, StringComparer.Ordinal);
            var ids = served.Select(g => g.Key).Concat(requested.Select(g => g.Key))
                .Concat(missed.Select(g => g.Key)).Distinct(StringComparer.Ordinal);
            Employees = new ReadOnlyDictionary<string, EmployeeSummary>(ids.ToDictionary(id => id,
                id => new EmployeeSummary(id, served[id], requested[id], missed[id].Count()), StringComparer.Ordinal));
            Guests = new ReadOnlyDictionary<string, GuestSummary>(visits.GroupBy(v => v.Receipt.Guest,
                StringComparer.Ordinal).ToDictionary(g => g.Key, g => new GuestSummary(g), StringComparer.Ordinal));
        }
    }

    internal sealed class VisitDetail
    {
        public int Day { get; }
        public int Number { get; }
        public ArrivalKind? Kind { get; }
        public int? Arrival { get; }
        public string MorningPreference { get; }
        public DailyVisit Receipt { get; }

        internal VisitDetail(DailyResult day, int index, ArrivalPlan plan)
        {
            Day = day.Day;
            Number = index + 1;
            Receipt = day.Visits[index];
            if (plan != null && plan.Guests[index] != Receipt.Guest)
                throw new InvalidOperationException("来店予定と伝票の客が一致しません。");
            Kind = plan?.Kind;
            Arrival = plan?.Times[index];
            MorningPreference = plan?.PreferredEmployees[index];
        }
    }

    internal sealed class EmployeeSummary
    {
        public int Completed { get; }
        public long Sales { get; }
        public int Rated { get; }
        public double? AverageScore { get; }
        public int Requests { get; }
        public int Met { get; }
        public int UnseatedRequests { get; }
        public double? MatchRate => PeriodSummary.Ratio(Met, Requests);

        internal EmployeeSummary(string id, IEnumerable<VisitDetail> served,
            IEnumerable<VisitDetail> requested, int unseated)
        {
            Completed = served.Count();
            Sales = served.Sum(v => (long)v.Receipt.Paid.Value);
            Rated = served.Count(v => v.Receipt.Satisfaction.HasValue);
            AverageScore = served.Average(v => v.Receipt.Satisfaction);
            Requests = requested.Count();
            Met = requested.Count(v => v.Receipt.Employee == id);
            UnseatedRequests = unseated;
        }
    }

    internal sealed class GuestSummary
    {
        public IReadOnlyList<VisitDetail> Visits { get; }
        public int LastDay { get; }
        public long Paid { get; }
        public int SatisfiedDays { get; }

        internal GuestSummary(IEnumerable<VisitDetail> visits)
        {
            Visits = Array.AsReadOnly(visits.ToArray());
            LastDay = Visits[Visits.Count - 1].Day;
            Paid = Visits.Sum(v => (long)(v.Receipt.Paid ?? 0));
            SatisfiedDays = Visits.Where(v => v.Receipt.Status == VisitStatus.Completed &&
                v.Receipt.Satisfaction >= ServiceRecords.SatisfactionThreshold).Select(v => v.Day).Distinct().Count();
        }
    }
}

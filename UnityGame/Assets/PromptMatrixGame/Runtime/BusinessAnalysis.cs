using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    // History contains posted days only. Plans can include the next morning or a live day.
    internal sealed partial class BusinessAnalysis
    {
        partial void AttachGoals(BusinessSave business);
        public PeriodSummary Current { get; }
        public PeriodSummary Previous { get; }
        public long? PersonnelChange => Current.Personnel - Previous?.Personnel;
        public double? PersonnelRateChange => Current.PersonnelRate - Previous?.PersonnelRate;
        public long? NetChange => Current.Net - Previous?.Net;
        public long? SalesChange => Current.Sales - Previous?.Sales;
        public int? VisitChange => Current.Visits.Count - Previous?.Visits.Count;
        public long? CampaignCostChange => Current.Campaigns?.Total.Added.Cost - Previous?.Campaigns?.Total.Added.Cost;
        public int? AddedVisitChange => Current.Campaigns?.Total.Added.Visits - Previous?.Campaigns?.Total.Added.Visits;
        public long? AddedSalesChange => Current.Campaigns?.Total.Added.Sales - Previous?.Campaigns?.Total.Added.Sales;
        public long? EquipmentCostChange => Current.EquipmentCost - Previous?.EquipmentCost;
        public double? OccupancyChange => Current.Activity.Occupancy - Previous?.Activity.Occupancy;
        public IReadOnlyDictionary<Equipment, InvestmentReview> Investments { get; }
        public int Window { get; }
        public ArrivalKind? Filter { get; }

        public BusinessAnalysis(BusinessSave business, int window, ArrivalKind? filter = null)
            : this(business.History, business.Plans, window, filter,
                business.UsesEquipment ? business.HiredOn.Count : 0, business) { }

        internal BusinessAnalysis(IReadOnlyList<DailyResult> history, IReadOnlyList<ArrivalPlan> plans,
            int window, ArrivalKind? filter = null, int initialStaff = 0, BusinessSave business = null)
        {
            if (window != 7 && window != 30) throw new ArgumentOutOfRangeException(nameof(window));
            if (filter.HasValue && (plans.Count == 0 || !Enum.IsDefined(typeof(ArrivalKind), filter.Value)))
                throw new ArgumentException("営業日の型を指定できません。", nameof(filter));
            Window = window;
            Filter = filter;
            Current = new PeriodSummary(history, plans, Math.Max(0, history.Count - window), history.Count, filter, business);
            if (history.Count >= 2 * window)
                Previous = new PeriodSummary(history, plans, history.Count - 2 * window, history.Count - window, filter, business);
            if (business?.UsesGoals == true) AttachGoals(business);
            var items = new[] { Equipment.WaitingArea, Equipment.Comfort, Equipment.FifthSeat, Equipment.RestRoom };
            Investments = new ReadOnlyDictionary<Equipment, InvestmentReview>(items.ToDictionary(
                item => item, item => new InvestmentReview(this, item, history, plans, initialStaff)));
        }
    }

    // Values here describe observations. A sale cannot be attributed to an upgrade from one ledger.
    internal sealed class EquipmentPeriod
    {
        public long AvailableSeatSteps { get; }
        public long UsedSeatSteps { get; }
        public double? Occupancy => AvailableSeatSteps == 0 ? (double?)null :
            (double)UsedSeatSteps / AvailableSeatSteps;
        public int FiveBusySteps { get; }
        public int ThirdPlaceAdmissions { get; }
        public int ExtendedSeatings { get; }
        public int ExtendedCompletions { get; }
        public int FifthSeatAssignments { get; }
        public int FifthSeatCompletions { get; }
        public int RestBeneficiaries { get; }
        public int ExtraRecovery { get; }
        public int TimedOutAfterSeatWait { get; }
        public int TimedOutAfterStaffWait { get; }
        public int TimedOutAfterInteractionWait { get; }

        internal EquipmentPeriod(IReadOnlyList<DailyResult> days)
        {
            foreach (var day in days)
            {
                AvailableSeatSteps += (long)day.Seats * day.OpeningSteps;
                FiveBusySteps += day.FiveBusySteps;
                foreach (var v in day.Visits)
                {
                    UsedSeatSteps += v.OpenSeatSteps;
                    if (day.Costs.Has(Equipment.WaitingArea) && v.QueuePositionAtArrival == 3)
                        ThirdPlaceAdmissions++;
                    if (day.Costs.Has(Equipment.Comfort) && v.SeatedAt - v.Arrival >= 4)
                    {
                        ExtendedSeatings++;
                        if (v.Status == VisitStatus.Completed) ExtendedCompletions++;
                    }
                    if (v.Seat == 5)
                    {
                        FifthSeatAssignments++;
                        if (v.Status == VisitStatus.Completed) FifthSeatCompletions++;
                    }
                    if (v.Status != VisitStatus.Timeout) continue;
                    // Reasons may overlap for a single visit.
                    if ((v.WaitReasons & WaitReason.NoSeat) != 0) TimedOutAfterSeatWait++;
                    if ((v.WaitReasons & WaitReason.NoStaff) != 0) TimedOutAfterStaffWait++;
                    if ((v.WaitReasons & WaitReason.NoInteraction) != 0) TimedOutAfterInteractionWait++;
                }
                if (!day.Costs.Has(Equipment.RestRoom)) continue;
                if (day.RecoveredBeforeOpening && (day.Costs.Purchased & Equipment.RestRoom) == 0)
                {
                    RestBeneficiaries += day.Schedule.Shifts.Count;
                    ExtraRecovery += day.Schedule.Shifts.Count *
                        (EmployeeShift.RecoveryAmount(true) - EmployeeShift.Recovery);
                }
                foreach (var shift in day.Schedule.Shifts.Values)
                {
                    if (shift.Kind != ShiftKind.Off) continue;
                    int extra = shift.NextFatigue(0, 0) - shift.NextFatigue(0, 0, true);
                    if (extra > 0) RestBeneficiaries++;
                    ExtraRecovery += extra;
                }
            }
        }
    }

    internal sealed class EquipmentSpending
    {
        public int OwnedDays { get; }
        public long Purchase { get; }
        public long Maintenance { get; }
        public long Total => Purchase + Maintenance;
        public int Uses { get; }

        internal EquipmentSpending(PeriodSummary period, Equipment item)
        {
            var rate = DailyCosts.Rate(item);
            OwnedDays = period.Days.Count(d => d.Costs.Has(item));
            Purchase = period.Days.Sum(d => (d.Costs.Purchased & item) != 0 ? rate.Price : 0L);
            Maintenance = OwnedDays * rate.Upkeep;
            var activity = period.Activity;
            Uses = item switch
            {
                Equipment.WaitingArea => activity.ThirdPlaceAdmissions,
                Equipment.Comfort => activity.ExtendedSeatings,
                Equipment.FifthSeat => activity.FifthSeatAssignments,
                Equipment.RestRoom => activity.RestBeneficiaries,
                _ => throw new ArgumentOutOfRangeException(nameof(item))
            };
        }
    }

    // Stage 13-C, forecast staffing, current automatic service, nine runs per scenario.
    // Keep the denominator and losses visible even when some runs recovered their outlay.
    internal sealed class InvestmentReference
    {
        public const int Trials = 9;
        public string Order { get; }
        public int Staff { get; }
        public int PositiveAt365 { get; }
        public int Recovered { get; }
        public double? MedianRecoveryDays { get; }
        public int MeanNetDifference365 { get; }

        private InvestmentReference(string order, int staff, int positive, int recovered, double? median, int net)
        {
            Order = order;
            Staff = staff;
            PositiveAt365 = positive;
            Recovered = recovered;
            MedianRecoveryDays = median;
            MeanNetDifference365 = net;
        }

        internal static InvestmentReference Find(Equipment item, int staff, Equipment prior)
        {
            const Equipment W = Equipment.WaitingArea, C = Equipment.Comfort,
                S = Equipment.FifthSeat, R = Equipment.RestRoom;
            return (item, staff, prior) switch
            {
                (W, 1, 0) => new InvestmentReference("W", staff, 0, 0, null, -18354),
                (W, 2, 0) => new InvestmentReference("W", staff, 0, 0, null, -23969),
                (W, 4, 0) => new InvestmentReference("W", staff, 0, 2, 76.5, -6657),
                (W, 5, 0) => new InvestmentReference("HW", staff, 0, 0, null, -15040),
                (C, 1, W) => new InvestmentReference("WC", staff, 9, 9, 16, 29022),
                (C, 2, W) => new InvestmentReference("WC", staff, 8, 8, 15, 20496),
                (C, 4, W) => new InvestmentReference("WC", staff, 9, 9, 13, 34562),
                (C, 5, W) => new InvestmentReference("HWC", staff, 9, 9, 20, 32509),
                (C, 5, W | S) => new InvestmentReference("HWSC", staff, 9, 9, 13, 30671),
                (S, 5, 0) => new InvestmentReference("HS", staff, 9, 9, 54, 9219),
                (S, 5, W) => new InvestmentReference("HWS", staff, 9, 9, 79, 7357),
                (S, 5, W | C) => new InvestmentReference("HWCS", staff, 9, 9, 112, 5519),
                (R, 1, 0) => new InvestmentReference("R", staff, 0, 0, null, -2602),
                (R, 2, 0) => new InvestmentReference("R", staff, 5, 5, 57, 8557),
                (R, 4, 0) => new InvestmentReference("R", staff, 9, 9, 11, 33358),
                (R, 5, 0) => new InvestmentReference("HR", staff, 0, 1, 71, -2802),
                _ => null
            };
        }
    }

    internal enum InvestmentStatus { Legacy, Owned, RequiresWaitingArea, RequiresFiveStaff, Eligible }

    internal sealed class InvestmentReview
    {
        public Equipment Item { get; }
        public InvestmentStatus Status { get; }
        public int SignalDays { get; }
        public double RequiredDailyMargin { get; }
        public EquipmentSpending Current { get; }
        public EquipmentSpending Previous { get; }
        public long? CostChange => Current.Total - Previous?.Total;
        public int? UseChange => Current.Uses - Previous?.Uses;
        public int? PurchaseDay { get; }
        public int HeldDays { get; }
        public long LifetimeCost { get; }
        public int BeforeDays { get; }
        public int AfterDays { get; }
        public double? BeforeDailyNet { get; }
        public double? AfterDailyNet { get; }
        public double? DailyNetChange => AfterDailyNet - BeforeDailyNet;
        public InvestmentReference Reference { get; }

        internal InvestmentReview(BusinessAnalysis report, Equipment item, IReadOnlyList<DailyResult> history,
            IReadOnlyList<ArrivalPlan> plans, int initialStaff)
        {
            Item = item;
            var rate = DailyCosts.Rate(item);
            RequiredDailyMargin = rate.Upkeep + (double)rate.Price / report.Window;
            // Count observable pressure, not customers the purchase would necessarily save.
            SignalDays = report.Current.Days.Count(day => item switch
            {
                Equipment.WaitingArea => day.Count(VisitStatus.Full) > 0,
                Equipment.Comfort => day.Count(VisitStatus.Timeout) > 0,
                Equipment.FifthSeat => day.Visits.Any(v => v.Status == VisitStatus.Timeout &&
                    (v.WaitReasons & WaitReason.NoSeat) != 0),
                Equipment.RestRoom => day.RecoveredBeforeOpening || (day.Schedule != null &&
                    day.Schedule.Shifts.Values.Any(s => s.Kind == ShiftKind.Off && s.Fatigue > EmployeeShift.Recovery)),
                _ => false
            });
            Current = new EquipmentSpending(report.Current, item);
            if (report.Previous != null) Previous = new EquipmentSpending(report.Previous, item);
            var purchase = history.FirstOrDefault(d => (d.Costs.Purchased & item) != 0);
            var context = purchase ?? history.LastOrDefault();
            int staff = context?.HiredOn?.Count ?? initialStaff;
            var owned = context?.Costs.Owned ?? Equipment.None;
            Status = initialStaff == 0 ? InvestmentStatus.Legacy :
                purchase != null ? InvestmentStatus.Owned :
                item == Equipment.Comfort && (owned & Equipment.WaitingArea) == 0 ? InvestmentStatus.RequiresWaitingArea :
                item == Equipment.FifthSeat && staff < 5 ? InvestmentStatus.RequiresFiveStaff : InvestmentStatus.Eligible;
            if (initialStaff > 0 && (purchase == null || (purchase.Costs.Purchased == item && purchase.Costs.Hiring == 0)))
                Reference = InvestmentReference.Find(item, staff, owned & ~item);
            if (purchase == null) return;
            PurchaseDay = purchase.Day;
            HeldDays = history.Count - purchase.Day + 1;
            LifetimeCost = rate.Price + rate.Upkeep * HeldDays;
            // Keep the two calendar windows anchored to the purchase even when filtering.
            int index = purchase.Day - 1;
            bool Include(int i) => !report.Filter.HasValue || plans[i].Kind == report.Filter;
            long before = 0, after = 0;
            for (int i = Math.Max(0, index - report.Window); i < index; i++)
                if (Include(i)) { before += history[i].Net; BeforeDays++; }
            for (int i = index; i < Math.Min(history.Count, index + report.Window); i++)
                if (Include(i)) { after += history[i].Net; AfterDays++; }
            BeforeDailyNet = PeriodSummary.Ratio(before, BeforeDays);
            AfterDailyNet = PeriodSummary.Ratio(after, AfterDays);
        }
    }

    internal sealed partial class PeriodSummary
    {
        public int? FirstDay { get; }
        public int? LastDay { get; }
        public IReadOnlyList<DailyResult> Days { get; }
        public IReadOnlyList<VisitDetail> Visits { get; }
        public IReadOnlyDictionary<string, EmployeeSummary> Employees { get; }
        public IReadOnlyDictionary<string, GuestSummary> Guests { get; }
        public long Sales { get; }
        public EquipmentPeriod Activity { get; }
        private readonly Lazy<IReadOnlyDictionary<ServicePolicy, PolicySummary>> policies;
        public IReadOnlyDictionary<ServicePolicy, PolicySummary> Policies => policies.Value;
        private readonly Lazy<TrainingPeriod> training;
        public TrainingPeriod Training => training.Value;
        private readonly Lazy<CustomerPeriod> customers;
        public CustomerPeriod Customers => customers?.Value;
        private readonly Lazy<CampaignPeriod> campaigns;
        public CampaignPeriod Campaigns => campaigns?.Value;
        public long AdCost { get; }
        public long EventCost { get; }
        public long CampaignCost => AdCost + EventCost;
        public long EquipmentCost => Purchases + Maintenance;
        public long BasicCosts => DailyLedger.BasicCost * Days.Count;
        public long Purchases { get; }
        public long Maintenance { get; }
        public long Retainers { get; }
        public long Wages { get; }
        public long Hiring { get; }
        public long Personnel => Retainers + Wages + Hiring;
        public double? PersonnelRate => Sales == 0 || !Days.Any(d => d.Schedule != null) ?
            (double?)null : (double)Personnel / Sales;
        public int RecoveryDays => Days.Count(d => d.RecoveredBeforeOpening);
        public double? NetPerElapsedDay => Ratio(Net, Days.Count + RecoveryDays);
        public int WaitedForSeat { get; }
        public int WaitedForStaff { get; }
        public int WaitedForInteraction { get; }
        public int OffShiftRequests { get; }
        public long Expenses => BasicCosts + Purchases + Maintenance + Personnel + CampaignCost;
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

        private readonly Lazy<PersonalityPeriod> personalities;
        public PersonalityPeriod Personalities => personalities?.Value;

        internal PeriodSummary(IReadOnlyList<DailyResult> history, IReadOnlyList<ArrivalPlan> plans,
            int start, int end, ArrivalKind? filter, BusinessSave business)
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
            Activity = new EquipmentPeriod(days);
            training = new Lazy<TrainingPeriod>(() => new TrainingPeriod(history, Days));
            // Other tabs need no lifetime scan. Keep the posted cutoff fixed as the ledger grows.
            var dates = new Lazy<Dictionary<string, GuestDates>>(() => GuestDates.Build(history, end));
            if (business?.UsesCampaigns == true)
                campaigns = new Lazy<CampaignPeriod>(() => new CampaignPeriod(business, this, dates.Value));
            policies = new Lazy<IReadOnlyDictionary<ServicePolicy, PolicySummary>>(
                () => PolicySummary.Build(plans, Days, dates.Value));
            Visits = visits.AsReadOnly();
            if (business?.UsesCustomers == true)
            {
                // Use the last posted roster, never an active hire or an unconfirmed draft.
                var roster = end == 0 ? Array.Empty<string>() : history[end - 1].HiredOn.Keys.ToArray();
                if (business.UsesPersonality)
                    personalities = new Lazy<PersonalityPeriod>(() => new PersonalityPeriod(this, roster, business.Profiles));
                customers = new Lazy<CustomerPeriod>(() => new CustomerPeriod(business, this, roster, end));
            }
            Sales = days.Sum(d => d.Sales);
            AdCost = days.Sum(d => (long)d.Costs.Campaign.AdCost);
            EventCost = days.Sum(d => (long)d.Costs.Campaign.EventCost);
            Purchases = days.Sum(d => d.Costs.Purchase);
            Maintenance = days.Sum(d => d.Costs.Maintenance);
            Retainers = days.Sum(d => d.Costs.Retainers);
            Wages = days.Sum(d => d.Costs.Wages);
            Hiring = days.Sum(d => d.Costs.Hiring);
            int Waited(WaitReason reason) => visits.Count(v => (v.Receipt.WaitReasons & reason) != 0);
            WaitedForSeat = Waited(WaitReason.NoSeat);
            WaitedForStaff = Waited(WaitReason.NoStaff);
            WaitedForInteraction = Waited(WaitReason.NoInteraction);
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
            // Use the calendar history for streaks, including days outside the filter/window.
            int Streak(string id)
            {
                int count = 0;
                for (int i = end - 1; i >= 0; i--)
                {
                    var d = history[i];
                    if (d.Schedule == null || !d.Schedule.Shifts.TryGetValue(id, out var shift) ||
                        shift.Kind == ShiftKind.Off) break;
                    count++;
                    if (d.RecoveredBeforeOpening) break;
                }
                return count;
            }
            var shifts = days.Where(d => d.Schedule != null)
                .SelectMany(d => d.Schedule.Shifts.Select(p => new ShiftRecord(d, p.Key, p.Value)))
                .ToLookup(row => row.Employee, StringComparer.Ordinal);
            var ids = shifts.Select(g => g.Key).Concat(served.Select(g => g.Key)).Concat(requested.Select(g => g.Key))
                .Concat(missed.Select(g => g.Key)).Distinct(StringComparer.Ordinal);
            Employees = new ReadOnlyDictionary<string, EmployeeSummary>(ids.ToDictionary(id => id,
                id => new EmployeeSummary(id, served[id], requested[id], missed[id].Count(), shifts[id], Streak(id)),
                StringComparer.Ordinal));
            OffShiftRequests = Employees.Values.Sum(e => e.OffShiftRequests);
            Guests = new ReadOnlyDictionary<string, GuestSummary>(visits.GroupBy(v => v.Receipt.Guest,
                StringComparer.Ordinal).ToDictionary(g => g.Key, g => new GuestSummary(g), StringComparer.Ordinal));
        }
    }

    // Every outcome group below uses the actual employee and final, adjusted satisfaction.
    internal sealed class CustomerOutcome
    {
        public int Completed { get; }
        public long Sales { get; }
        public long Satisfaction { get; }
        public int Satisfied { get; }
        public double? AveragePayment => PeriodSummary.Ratio(Sales, Completed);
        public double? AverageSatisfaction => PeriodSummary.Ratio(Satisfaction, Completed);
        public double? SatisfiedRate => PeriodSummary.Ratio(Satisfied, Completed);

        internal CustomerOutcome(IEnumerable<DailyVisit> completed)
        {
            foreach (var visit in completed)
            {
                Completed++;
                Sales += visit.Paid.Value;
                Satisfaction += visit.Satisfaction.Value;
                if (visit.Satisfaction.Value >= ServiceRecords.SatisfactionThreshold) Satisfied++;
            }
        }
    }

    internal sealed class CustomerSummary
    {
        public CustomerOutcome Total { get; }
        public CustomerOutcome NoRequest { get; }
        public CustomerOutcome Met { get; }
        public CustomerOutcome Substituted { get; }
        public int Requests => Met.Completed + Substituted.Completed;
        public double? MatchRate => PeriodSummary.Ratio(Met.Completed, Requests);
        public double? RequestRate => PeriodSummary.Ratio(Requests, Total.Completed);
        public int Cancelled { get; }
        public int CancelledRequests { get; }
        public int Unseated { get; }
        public int UnseatedRequests { get; }
        public int Visits => Total.Completed + Cancelled + Unseated;

        internal CustomerSummary(IEnumerable<VisitDetail> visits)
        {
            var completed = new List<DailyVisit>();
            foreach (var row in visits)
            {
                var v = row.Receipt;
                if (v.Status == VisitStatus.Completed) completed.Add(v);
                else if (v.Status == VisitStatus.Cancelled)
                {
                    Cancelled++;
                    if (row.MorningPreference != null) CancelledRequests++;
                }
                else
                {
                    Unseated++;
                    if (row.MorningPreference != null) UnseatedRequests++;
                }
            }
            Total = new CustomerOutcome(completed);
            NoRequest = new CustomerOutcome(completed.Where(v => v.PreferredEmployee == null));
            Met = new CustomerOutcome(completed.Where(v => v.PreferredEmployee == v.Employee));
            Substituted = new CustomerOutcome(completed.Where(v =>
                v.PreferredEmployee != null && v.PreferredEmployee != v.Employee));
        }
    }

    internal sealed class CustomerPeriod
    {
        public CustomerSummary Total { get; }
        public IReadOnlyDictionary<string, CustomerSummary> Guests { get; }
        public IReadOnlyDictionary<int, CustomerSummary> Stars { get; }
        public IReadOnlyDictionary<PreferenceFallback, CustomerOutcome> Fallbacks { get; }
        public IReadOnlyDictionary<string, CustomerSummary> RequestedEmployees { get; }
        public IReadOnlyDictionary<(string Guest, string Employee),
            (int Stars, bool Preferred, CustomerSummary Results)> Pairs { get; }
        public IReadOnlyList<(int Day, string Guest, string Before, string After)> Changes { get; }
        public int NewRequests { get; }
        public int Switches => Changes.Count - NewRequests;

        internal CustomerPeriod(BusinessSave business, PeriodSummary period, string[] staff, int end)
        {
            var guests = business.CustomerIds.ToArray();
            var visits = period.Visits;
            Total = new CustomerSummary(visits);
            var byGuest = visits.ToLookup(v => v.Receipt.Guest, StringComparer.Ordinal);
            Guests = new ReadOnlyDictionary<string, CustomerSummary>(guests.ToDictionary(
                id => id, id => new CustomerSummary(byGuest[id]), StringComparer.Ordinal));
            var requested = visits.ToLookup(v => v.MorningPreference, StringComparer.Ordinal);
            RequestedEmployees = new ReadOnlyDictionary<string, CustomerSummary>(staff.ToDictionary(
                id => id, id => new CustomerSummary(requested[id]), StringComparer.Ordinal));

            // A cancelled service has an actual pair but contributes no score or payment.
            var assigned = visits.Where(v => v.Receipt.Employee != null)
                .ToLookup(v => (v.Receipt.Guest, v.Receipt.Employee));
            var pairs = new Dictionary<(string, string), (int Stars, bool Preferred, CustomerSummary Results)>();
            var changes = new List<(int, string, string, string)>();
            foreach (var guest in guests)
            {
                string preferred = business.PreferredOn(end + 1, guest);
                foreach (var employee in staff)
                {
                    int stars = business.Customers.Affinity(employee, guest).Stars;
                    pairs.Add((guest, employee), (stars, preferred == employee,
                        new CustomerSummary(assigned[(guest, employee)])));
                }
            }
            Pairs = new ReadOnlyDictionary<(string, string), (int, bool, CustomerSummary)>(pairs);
            var byStar = assigned.SelectMany(group => group)
                .ToLookup(v => pairs[(v.Receipt.Guest, v.Receipt.Employee)].Stars);
            Stars = new ReadOnlyDictionary<int, CustomerSummary>(Enumerable.Range(0, 4)
                .ToDictionary(star => star, star => new CustomerSummary(byStar[star])));
            var fallback = visits.Select(v => v.Receipt).Where(v => v.Status == VisitStatus.Completed &&
                v.PreferredEmployee != null && v.PreferredEmployee != v.Employee).ToLookup(v => v.Fallback);
            Fallbacks = new ReadOnlyDictionary<PreferenceFallback, CustomerOutcome>(
                Enum.GetValues(typeof(PreferenceFallback)).Cast<PreferenceFallback>()
                    .Where(reason => reason != PreferenceFallback.None)
                    .ToDictionary(reason => reason, reason => new CustomerOutcome(fallback[reason])));

            // Compare adjacent mornings even on filtered days or when the guest did not visit.
            foreach (var day in period.Days)
                foreach (var guest in guests)
                {
                    string before = business.PreferredOn(day.Day, guest);
                    string after = business.PreferredOn(day.Day + 1, guest);
                    if (before == after) continue;
                    changes.Add((day.Day, guest, before, after));
                    if (before == null) NewRequests++;
                }
            Changes = changes.AsReadOnly();
        }
    }

    // One row per employee and posted day, including days off. Never use a live draft.
    internal sealed class TrainingRecord
    {
        public int Day { get; }
        public StaffGrowth After { get; }
        public string Employee => After.Employee;
        public TrainingPolicy Policy => After.Policy;
        public EmployeeShift Shift { get; }
        public int NextFatigue { get; }
        public int FatigueRelief { get; }
        public int Assigned { get; }
        public int Completed { get; }
        public int Experience { get; }
        public int ServiceGain { get; }
        public int SpeedGain { get; }
        public int StaminaGain { get; }

        internal TrainingRecord(DailyResult day, StaffGrowth before, StaffGrowth after,
            IEnumerable<DailyVisit> visits)
        {
            Day = day.Day;
            After = after;
            Shift = day.Schedule.Shifts[Employee];
            NextFatigue = day.NextFatigue[Employee];
            int extension = 0;
            foreach (var visit in visits)
            {
                Assigned++;
                if (visit.Status == VisitStatus.Completed) Completed++;
                extension += visit.ExtensionSteps;
            }
            Experience = StaffGrowth.Experience(Shift.Kind, Assigned, Completed);
            FatigueRelief = Shift.NextFatigue(Completed, extension, day.Costs.Has(Equipment.RestRoom)) - NextFatigue;
            ServiceGain = after.Service.Level - (before?.Service.Level ?? StaffAbility.Initial);
            SpeedGain = after.Speed.Level - (before?.Speed.Level ?? StaffAbility.Initial);
            StaminaGain = after.Stamina.Level - (before?.Stamina.Level ?? StaffAbility.Initial);
        }
    }

    internal sealed class TrainingSummary
    {
        public IReadOnlyList<TrainingRecord> Records { get; }
        public int WorkDays { get; }
        public int DaysOff => Records.Count - WorkDays;
        public int Assigned { get; }
        public int Completed { get; }
        public int Experience { get; }
        public int ServiceGain { get; }
        public int SpeedGain { get; }
        public int StaminaGain { get; }
        public int NeedsRest { get; }
        public int FatigueRelief { get; }
        public double? AverageNextFatigue { get; }
        public double? ExperiencePerWorkDay => PeriodSummary.Ratio(Experience, WorkDays);
        public double? CompletedPerWorkDay => PeriodSummary.Ratio(Completed, WorkDays);

        internal TrainingSummary(IEnumerable<TrainingRecord> source)
        {
            Records = source.ToList().AsReadOnly();
            int fatigue = 0;
            foreach (var row in Records)
            {
                if (row.Shift.Kind != ShiftKind.Off) WorkDays++;
                Assigned += row.Assigned;
                Completed += row.Completed;
                Experience += row.Experience;
                ServiceGain += row.ServiceGain;
                SpeedGain += row.SpeedGain;
                StaminaGain += row.StaminaGain;
                fatigue += row.NextFatigue;
                FatigueRelief += row.FatigueRelief;
                if (row.NextFatigue == EmployeeShift.Limit) NeedsRest++;
            }
            AverageNextFatigue = PeriodSummary.Ratio(fatigue, Records.Count);
        }
    }

    internal sealed class TrainingPeriod
    {
        public TrainingSummary Total { get; }
        public IReadOnlyDictionary<string, TrainingSummary> Employees { get; }
        public IReadOnlyDictionary<TrainingPolicy, TrainingSummary> Policies { get; }

        internal TrainingPeriod(IReadOnlyList<DailyResult> history, IReadOnlyList<DailyResult> days)
        {
            var rows = new List<TrainingRecord>();
            foreach (var day in days)
            {
                if (day.NextTraining == null) continue;
                // Use yesterday even if it was outside the window or excluded by the filter.
                var prior = day.Day > 1 ? history[day.Day - 2].NextTraining : null;
                var assigned = day.Visits.ToLookup(v => v.Employee, StringComparer.Ordinal);
                foreach (var pair in day.NextTraining)
                {
                    StaffGrowth before = null;
                    prior?.TryGetValue(pair.Key, out before);
                    rows.Add(new TrainingRecord(day, before, pair.Value, assigned[pair.Key]));
                }
            }
            Total = new TrainingSummary(rows);
            Employees = new ReadOnlyDictionary<string, TrainingSummary>(
                rows.GroupBy(r => r.Employee, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => new TrainingSummary(g), StringComparer.Ordinal));
            var byPolicy = rows.ToLookup(r => r.Policy);
            Policies = new ReadOnlyDictionary<TrainingPolicy, TrainingSummary>(
                Enum.GetValues(typeof(TrainingPolicy)).Cast<TrainingPolicy>()
                    .ToDictionary(p => p, p => new TrainingSummary(byPolicy[p])));
        }
    }

    // Shared by policy and campaign reports, independent of the selected calendar filter.
    internal sealed class GuestDates
    {
        public int First, LastSatisfied, SatisfiedDays;
        public int? RegularSince;
        public DailyVisit FirstVisit, QualifyingVisit;

        internal static Dictionary<string, GuestDates> Build(IReadOnlyList<DailyResult> history, int end)
        {
            // Earlier visits count even outside the period, arrival filter or policy.
            var dates = new Dictionary<string, GuestDates>(StringComparer.Ordinal);
            for (int i = 0; i < end; i++)
            {
                var day = history[i];
                foreach (var v in day.Visits)
                {
                    if (!dates.TryGetValue(v.Guest, out var guest))
                        dates.Add(v.Guest, guest = new GuestDates { First = day.Day, FirstVisit = v });
                    if (day.RegularsEnabled && v.Status == VisitStatus.Completed &&
                        v.Satisfaction >= ServiceRecords.SatisfactionThreshold && guest.LastSatisfied != day.Day)
                    {
                        guest.LastSatisfied = day.Day;
                        if (++guest.SatisfiedDays == OpeningConditions.RegularAt)
                        {
                            guest.RegularSince = day.Day;
                            guest.QualifyingVisit = v;
                        }
                    }
                }
            }
            return dates;
        }
    }

    internal enum CampaignUsage { None, Advertising, Event, Combined }

    // A receipt has one source. Fees are attributed to that source, never to each visit.
    internal sealed class CampaignTraffic
    {
        public int Visits { get; }
        public int FirstDayVisits { get; }
        public int ReturningVisits => Visits - FirstDayVisits - RegularVisits;
        public int RegularVisits { get; }
        public int NewGuests { get; }
        public int NewRegulars { get; }
        public int Completed { get; }
        public int Full { get; }
        public int Timeout { get; }
        public int Closing { get; }
        public int Cancelled { get; }
        public int Requests { get; }
        public int Met { get; }
        public int UnseatedRequests { get; }
        public long Sales { get; }
        public long Cost { get; }
        // Not incremental profit: existing guests, staffing and other costs can also change.
        public long SalesLessCost => Sales - Cost;
        public double? SalesPerCost => Cost == 0 ? (double?)null : (double)Sales / Cost;
        public double? CostPerVisit => PeriodSummary.Ratio(Cost, Visits);
        public double? CostPerCompletion => PeriodSummary.Ratio(Cost, Completed);
        public double? CompletionRate => PeriodSummary.Ratio(Completed, Visits);
        public double? DepartureRate => PeriodSummary.Ratio(Full + Timeout + Closing, Visits);
        public double? MatchRate => PeriodSummary.Ratio(Met, Requests);

        internal CampaignTraffic(IEnumerable<VisitDetail> rows, long cost, Dictionary<string, GuestDates> dates)
        {
            Cost = cost;
            foreach (var row in rows)
            {
                var v = row.Receipt;
                var guest = dates[v.Guest];
                Visits++;
                if (guest.First == row.Day) FirstDayVisits++;
                if (guest.RegularSince < row.Day) RegularVisits++;
                if (guest.FirstVisit == v) NewGuests++;
                if (guest.QualifyingVisit == v) NewRegulars++;
                if (v.Employee == null && row.MorningPreference != null) UnseatedRequests++;
                switch (v.Status)
                {
                    case VisitStatus.Completed:
                        Completed++;
                        Sales += v.Paid.Value;
                        if (v.PreferredEmployee != null)
                        {
                            Requests++;
                            if (v.Employee == v.PreferredEmployee) Met++;
                        }
                        break;
                    case VisitStatus.Cancelled: Cancelled++; break;
                    case VisitStatus.Full: Full++; break;
                    case VisitStatus.Timeout: Timeout++; break;
                    case VisitStatus.Closing: Closing++; break;
                    default: throw new InvalidOperationException("未確定の集客伝票です。");
                }
            }
        }
    }

    // Net covers whole operating days. Only the source breakdown isolates promoted guests.
    internal sealed class CampaignSummary
    {
        public int Days { get; }
        public int AdDays { get; }
        public int SpreadDays { get; }
        public int EventDays { get; }
        public int CombinedDays { get; }
        public int Trimmed { get; }
        public int FallbackDays { get; }
        public long Sales { get; }
        public long Expenses { get; }
        public long Net => Sales - Expenses;
        public double? NetPerDay => PeriodSummary.Ratio(Net, Days);
        public CampaignTraffic Natural { get; }
        public CampaignTraffic Advertising { get; }
        public CampaignTraffic Events { get; }
        public CampaignTraffic Added { get; }

        internal CampaignSummary(BusinessSave business, IEnumerable<DailyResult> days,
            ILookup<int, VisitDetail> visits, Dictionary<string, GuestDates> dates)
        {
            long ads = 0, events = 0;
            var rows = new List<VisitDetail>();
            foreach (var day in days)
            {
                var charge = day.Costs.Campaign;
                Days++;
                Sales += day.Sales;
                Expenses += day.Expenses;
                ads += charge.AdCost;
                events += charge.EventCost;
                if (charge.AdCost > 0) AdDays++;
                if (charge.Spread) SpreadDays++;
                if (charge.EventCost > 0)
                {
                    EventDays++;
                    if (charge.AdCost > 0) CombinedDays++;
                    var plan = business.CampaignOn(day.Day);
                    Trimmed += plan.Trimmed;
                    if (plan.EventFallback) FallbackDays++;
                }
                rows.AddRange(visits[day.Day]);
            }
            var sources = rows.ToLookup(v => v.Receipt.Source);
            Natural = new CampaignTraffic(sources[ArrivalSource.Natural], 0, dates);
            Advertising = new CampaignTraffic(sources[ArrivalSource.Advertisement], ads, dates);
            Events = new CampaignTraffic(sources[ArrivalSource.Event], events, dates);
            Added = new CampaignTraffic(rows.Where(v => v.Receipt.Source != ArrivalSource.Natural), ads + events, dates);
        }
    }

    internal sealed class CampaignPeriod
    {
        public CampaignSummary Total { get; }
        public IReadOnlyDictionary<int, CampaignSummary> Daily { get; }
        public IReadOnlyDictionary<CampaignAd, CampaignSummary> ByAd { get; }
        public IReadOnlyDictionary<CampaignSeason, CampaignSummary> ByEvent { get; }
        public IReadOnlyDictionary<CampaignUsage, CampaignSummary> ByUsage { get; }

        internal CampaignPeriod(BusinessSave business, PeriodSummary period, Dictionary<string, GuestDates> dates)
        {
            var visits = period.Visits.ToLookup(v => v.Day);
            CampaignSummary Group(IEnumerable<DailyResult> days) => new CampaignSummary(business, days, visits, dates);
            IReadOnlyDictionary<T, CampaignSummary> Split<T>(ILookup<T, DailyResult> groups) where T : struct, Enum =>
                new ReadOnlyDictionary<T, CampaignSummary>(Enum.GetValues(typeof(T)).Cast<T>()
                    .ToDictionary(key => key, key => Group(groups[key])));

            Total = Group(period.Days);
            Daily = new ReadOnlyDictionary<int, CampaignSummary>(period.Days.ToDictionary(
                d => d.Day, d => Group(new[] { d })));
            ByAd = Split(period.Days.ToLookup(d => d.Costs.Campaign.Ad));
            ByEvent = Split(period.Days.Where(d => d.Costs.Campaign.EventCost > 0)
                .ToLookup(d => new CampaignCalendar(d.Day).Season));
            ByUsage = Split(period.Days.ToLookup(d => Usage(d.Costs.Campaign)));
        }

        private static CampaignUsage Usage(CampaignCharge charge)
        {
            if (charge.EventCost > 0)
                return charge.AdCost > 0 ? CampaignUsage.Combined : CampaignUsage.Event;
            return charge.AdCost > 0 ? CampaignUsage.Advertising : CampaignUsage.None;
        }
    }

    // Include manually served guests and all expenses on days with this opening policy.
    internal sealed class PolicySummary
    {
        public ServicePolicy Policy { get; }
        public IReadOnlyList<DailyResult> Days { get; }
        public IReadOnlyDictionary<ArrivalKind, int> DaysByKind { get; }
        public IReadOnlyDictionary<int, int> DaysByStaff { get; }
        public double? AverageStaff { get; }
        public int Visits { get; }
        public int Completed { get; }
        public int Timeout { get; }
        public int Closing { get; }
        public int Full { get; }
        public int Cancelled { get; }
        public int Steps { get; }
        public int RepeatVisits { get; }
        public int? NewRegulars { get; }
        public int? RegularVisits { get; }
        public long Sales { get; }
        public long Expenses { get; }
        public long Net => Sales - Expenses;
        public double? NetPerDay => PeriodSummary.Ratio(Net, Days.Count);
        public double? VisitsPerDay => PeriodSummary.Ratio(Visits, Days.Count);
        public double? CompletionRate => PeriodSummary.Ratio(Completed, Visits);
        public double? AveragePayment => PeriodSummary.Ratio(Sales, Completed);
        public double? AverageSteps => PeriodSummary.Ratio(Steps, Completed);
        public double? SalesPerStep => PeriodSummary.Ratio(Sales, Steps);
        public double? AverageScore { get; }
        public double? AverageRawScore { get; }

        internal static IReadOnlyDictionary<ServicePolicy, PolicySummary> Build(
            IReadOnlyList<ArrivalPlan> plans, IReadOnlyList<DailyResult> days, Dictionary<string, GuestDates> dates)
        {
            var groups = days.ToLookup(d => d.Policy);
            return new ReadOnlyDictionary<ServicePolicy, PolicySummary>(
                Enum.GetValues(typeof(ServicePolicy)).Cast<ServicePolicy>().ToDictionary(
                    p => p, p => new PolicySummary(p, groups[p].ToArray(), plans, dates)));
        }

        private PolicySummary(ServicePolicy policy, DailyResult[] days,
            IReadOnlyList<ArrivalPlan> plans, Dictionary<string, GuestDates> dates)
        {
            Policy = policy;
            Days = Array.AsReadOnly(days);
            var staff = days.Where(d => d.Schedule != null)
                .Select(d => d.Schedule.Shifts.Values.Count(s => s.Kind != ShiftKind.Off)).ToArray();
            DaysByStaff = new ReadOnlyDictionary<int, int>(staff.GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count()));
            if (staff.Length == days.Length) AverageStaff = PeriodSummary.Ratio(staff.Sum(), staff.Length);
            DaysByKind = new ReadOnlyDictionary<ArrivalKind, int>(plans.Count == 0
                ? new Dictionary<ArrivalKind, int>()
                : days.GroupBy(d => plans[d.Day - 1].Kind).ToDictionary(g => g.Key, g => g.Count()));

            int regularVisits = 0, newRegulars = 0;
            long score = 0, raw = 0;
            foreach (var day in days)
            {
                Sales += day.Sales;
                Expenses += day.Expenses;
                Timeout += day.Count(VisitStatus.Timeout);
                Closing += day.Count(VisitStatus.Closing);
                Full += day.Count(VisitStatus.Full);
                Cancelled += day.Count(VisitStatus.Cancelled);
                var qualified = new HashSet<string>(StringComparer.Ordinal);
                foreach (var v in day.Visits)
                {
                    Visits++;
                    var guest = dates[v.Guest];
                    if (guest.First < day.Day) RepeatVisits++;
                    if (guest.RegularSince < day.Day) regularVisits++;
                    if (guest.RegularSince == day.Day && qualified.Add(v.Guest)) newRegulars++;
                    if (v.Status != VisitStatus.Completed) continue;
                    Completed++;
                    Steps += v.ServiceSteps;
                    score += v.Satisfaction.Value;
                    raw += v.RawSatisfaction.Value;
                }
            }
            if (days.Length > 0 && days.All(d => d.RegularsEnabled))
            {
                RegularVisits = regularVisits;
                NewRegulars = newRegulars;
            }
            AverageScore = PeriodSummary.Ratio(score, Completed);
            AverageRawScore = PeriodSummary.Ratio(raw, Completed);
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

    internal sealed class ShiftRecord
    {
        public string Employee { get; }
        public int Day { get; }
        public EmployeeShift Shift { get; }
        public int NextFatigue { get; }
        public int ExtensionSteps { get; }
        public int Completed { get; }
        public bool Recovered { get; }
        public long Wage => DailyCosts.Pay(Shift.Kind);

        internal ShiftRecord(DailyResult day, string id, EmployeeShift shift)
        {
            Employee = id;
            Day = day.Day;
            Shift = shift;
            NextFatigue = day.NextFatigue[id];
            ExtensionSteps = day.Visits.Where(v => v.Employee == id).Sum(v => v.ExtensionSteps);
            Completed = day.Visits.Count(v => v.Employee == id && v.Status == VisitStatus.Completed);
            Recovered = day.RecoveredBeforeOpening;
        }
    }

    internal sealed class ReactionSummary
    {
        public int Completed { get; }
        public double? AverageSatisfaction { get; }
        public IReadOnlyDictionary<string, int> Counts { get; }
        public int Actions { get; }
        public double? Rate(string id) => PeriodSummary.Ratio(Counts[id], Actions);

        internal ReactionSummary(IEnumerable<DailyVisit> receipts)
        {
            var ids = NormalPlayRulesV2.Reactions;
            var counts = new int[ids.Count];
            long satisfaction = 0;
            foreach (var visit in receipts)
            {
                Completed++;
                satisfaction += visit.Satisfaction.Value;
                for (int i = 0; i < counts.Length; i++)
                    counts[i] += visit.Personality.Reactions[i];
            }
            AverageSatisfaction = PeriodSummary.Ratio(satisfaction, Completed);
            Actions = counts.Sum();
            Counts = new ReadOnlyDictionary<string, int>(
                Enumerable.Range(0, ids.Count).ToDictionary(i => ids[i], i => counts[i]));
        }
    }

    internal sealed class PersonalitySummary
    {
        public string Personality { get; }
        public string Style { get; }
        public string Skill { get; }
        public int WorkDays { get; }
        public int Completed => Total.Completed;
        public int Eligible { get; }
        public int Activated { get; }
        public int Applied { get; }
        public double? ActivationRate => PeriodSummary.Ratio(Activated, Eligible);
        public double? ApplicationRate => PeriodSummary.Ratio(Applied, Activated);
        public int Requests { get; }
        public int Met { get; }
        public int Backup { get; }
        public double? RequestShare { get; }
        public double? CompletionShare { get; }
        public ReactionSummary Total { get; }
        public IReadOnlyList<ReactionSummary> ByStars { get; }

        internal PersonalitySummary(string id, PersonalityRoster profiles, PeriodSummary period,
            IEnumerable<DailyVisit> served)
        {
            Personality = profiles.PersonalityOf(id);
            var profile = profiles.For(id);
            Style = profile.Style;
            Skill = profile.Skill;
            if (period.Employees.TryGetValue(id, out var employee))
            {
                WorkDays = employee.WorkDays;
                Requests = employee.Requests;
                Met = employee.Met;
            }
            var stars = served.ToLookup(v => v.Personality.Stars);
            Total = new ReactionSummary(served);
            ByStars = Array.AsReadOnly(Enumerable.Range(0, 4).Select(i => new ReactionSummary(stars[i])).ToArray());
            Eligible = served.Count(v => v.Personality.Eligible);
            Activated = served.Count(v => v.Personality.Activated);
            Applied = served.Count(v => v.Personality.Applied);
            Backup = served.Count(v => v.PreferredEmployee != null && v.PreferredEmployee != id);
            RequestShare = PeriodSummary.Ratio(Requests, period.Requests);
            CompletionShare = PeriodSummary.Ratio(Completed, period.Completed);
        }
    }

    internal sealed class PersonalityPeriod
    {
        public IReadOnlyDictionary<string, PersonalitySummary> Employees { get; }
        public double? TopRequestShare { get; }
        public double? TopCompletionShare { get; }

        internal PersonalityPeriod(PeriodSummary period, IEnumerable<string> roster, PersonalityRoster profiles)
        {
            var served = period.Visits.Select(v => v.Receipt).Where(v => v.Status == VisitStatus.Completed)
                .ToLookup(v => v.Employee, StringComparer.Ordinal);
            Employees = new ReadOnlyDictionary<string, PersonalitySummary>(roster.OrderBy(id => id, StringComparer.Ordinal)
                .ToDictionary(id => id, id => new PersonalitySummary(id, profiles, period, served[id])));
            TopRequestShare = Employees.Values.Max(row => row.RequestShare);
            TopCompletionShare = Employees.Values.Max(row => row.CompletionShare);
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

        public IReadOnlyList<ShiftRecord> Shifts { get; }
        public int DaysOff => Shifts.Count(s => s.Shift.Kind == ShiftKind.Off);
        public int WorkDays => Shifts.Count - DaysOff;
        public long Wages => Shifts.Sum(s => s.Wage);
        public int ExtensionSteps => Shifts.Sum(s => s.ExtensionSteps);
        public int OffShiftRequests { get; }
        public int ConsecutiveDays { get; }

        internal EmployeeSummary(string id, IEnumerable<VisitDetail> served,
            IEnumerable<VisitDetail> requested, int unseated, IEnumerable<ShiftRecord> shifts, int streak)
        {
            ConsecutiveDays = streak;
            Shifts = shifts.ToList().AsReadOnly();
            OffShiftRequests = requested.Count(v => v.Receipt.Fallback == PreferenceFallback.BeforeShift ||
                v.Receipt.Fallback == PreferenceFallback.ShiftEnded || v.Receipt.Fallback == PreferenceFallback.DayOff ||
                v.Receipt.Fallback == PreferenceFallback.NeedsRest);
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

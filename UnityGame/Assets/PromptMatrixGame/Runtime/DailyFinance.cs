using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class ManualFloor
    {
        internal int WaitingCapacity => capacity;
        internal int WaitingPatience => patience;
        internal uint DaySeed => seed;
        internal bool AllArrived => visits.Count == arrivals.Length;

        // Use the package's complete floor before narrowing it to today's guests or employees.
        internal string[] PlayableEmployees()
        {
            if (Revision != 0 || Schedule != null) throw new InvalidOperationException();
            bool CanStart(string id)
            {
                foreach (var guest in guests.Distinct(StringComparer.Ordinal))
                foreach (var type in interactionOrder)
                {
                    try { start(id, guest, type, seed); return true; }
                    catch (System.IO.InvalidDataException) { }
                }
                return false;
            }
            return employees.Where(CanStart).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }
    }

    // Copy the ledger values, never the live session or its mutable assets.
    internal sealed class DailyVisit
    {
        public Guid Id { get; }
        public string Guest { get; }
        public VisitStatus Status { get; }
        public int? Paid { get; }

        public string Employee { get; }
        public string RecommendedEmployee { get; }
        public string PreferredEmployee { get; }
        public PreferenceFallback Fallback { get; }
        public RecommendationReason Reason { get; }
        public string SkilledInteraction { get; }
        public int? RawSatisfaction { get; }
        public WaitReason WaitReasons { get; }
        public int ExtensionSteps { get; }
        public int? Satisfaction { get; }
        // GroupBy preserves first appearance, including a return to an earlier interaction.
        public IReadOnlyList<(string Id, int Count)> Actions { get; } = Array.Empty<(string, int)>();
        public string MainInteraction { get; }

        internal DailyVisit(FloorVisit visit, WorkSchedule schedule = null)
        {
            Id = visit.Id;
            Guest = visit.Guest;
            Status = visit.Status;
            WaitReasons = visit.WaitReasons;
            switch (Status)
            {
                case VisitStatus.Completed:
                case VisitStatus.Cancelled:
                    bool cancelled = Status == VisitStatus.Cancelled;
                    if (visit.Phase != PlayPhaseV3.Finished ||
                        cancelled != (visit.State.End == NormalPlayEndV2.Cancelled) ||
                        (cancelled ? visit.Paid != 0 : visit.Score == null || visit.Paid != visit.Score.Fee))
                        throw new InvalidOperationException("精算内容が一致しません。");
                    Employee = visit.Employee;
                    ExtensionSteps = visit.ExtensionSteps;
                    RecommendedEmployee = visit.Advice?.Employee;
                    PreferredEmployee = visit.Advice?.PreferredEmployee;
                    Fallback = PreferredEmployee != null && PreferredEmployee == RecommendedEmployee &&
                        Employee != PreferredEmployee ? PreferenceFallback.ManualChoice :
                        visit.Advice?.Fallback ?? PreferenceFallback.None;
                    Reason = visit.Advice?.Reason ?? RecommendationReason.None;
                    SkilledInteraction = visit.Advice?.SkilledInteraction;
                    if (string.IsNullOrWhiteSpace(Employee))
                        throw new InvalidOperationException("担当が記録されていません。");
                    if (!cancelled)
                    {
                        RawSatisfaction = visit.Score.Total;
                        Satisfaction = schedule == null ? RawSatisfaction.Value :
                            schedule.Shifts[Employee].AdjustSatisfaction(RawSatisfaction.Value);
                        Actions = visit.History.Where(e => e.Kind == EntryKindV3.Action)
                            .GroupBy(e => e.From, StringComparer.Ordinal)
                            .Select(g => (g.Key, g.Count())).ToList().AsReadOnly();
                        MainInteraction = Actions.OrderByDescending(a => a.Count).FirstOrDefault().Id;
                    }
                    Paid = visit.Paid;
                    break;
                case VisitStatus.Full:
                case VisitStatus.Timeout:
                case VisitStatus.Closing:
                    if (visit.Session != null) throw new InvalidOperationException("退店記録が不正です。");
                    break;
                default:
                    throw new InvalidOperationException("未確定の来店があります。");
            }
        }
    }

    internal readonly struct DailyCosts
    {
        public const long Price = 500;
        public const long Upkeep = 50;
        public long Purchase { get; }
        public long Maintenance { get; }
        public long Retainers { get; }
        public long Wages { get; }
        public long Hiring { get; }
        public long Personnel => Retainers + Wages + Hiring;
        public long Total => DailyLedger.BasicCost + Purchase + Maintenance + Personnel;
        public int Capacity => Maintenance == 0 ? 2 : 3;

        internal DailyCosts(bool owned, bool buy, WorkSchedule schedule = null, long hiring = 0)
        {
            if (owned && buy) throw new InvalidOperationException("待合は購入済みです。");
            Purchase = buy ? Price : 0;
            Maintenance = owned || buy ? Upkeep : 0;
            Retainers = schedule == null ? 0 : 30L * schedule.Shifts.Count;
            Wages = schedule == null ? 0 : schedule.Shifts.Values.Sum(s => Pay(s.Kind));
            Hiring = hiring;
        }

        public static long Pay(ShiftKind kind) => kind switch
        {
            ShiftKind.Off => 0,
            ShiftKind.Early => 100,
            ShiftKind.Late => 130,
            ShiftKind.FullDay => 200,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        // Legacy businesses only check funding for equipment purchases.
        public long Shortfall(long balance) =>
            (Purchase == 0 && Personnel == 0) || balance >= Total ? 0 : checked(Total - balance);
    }

    internal sealed class DailyResult
    {
        public IReadOnlyDictionary<string, int> HiredOn { get; }
        public bool Deferred { get; }
        public bool RecoveredBeforeOpening { get; }
        public int Day { get; }
        public int Seats { get; }
        public uint Seed { get; }
        public long Opening { get; }
        public long Sales { get; }
        public DailyCosts Costs { get; }
        public long Expenses => Costs.Total;
        public long Net => Sales - Expenses;
        public long Closing { get; }
        public IReadOnlyList<DailyVisit> Visits { get; }
        public WorkSchedule Schedule { get; }
        public IReadOnlyDictionary<string, int> NextFatigue { get; }
        public int Count(VisitStatus status) => Visits.Count(v => v.Status == status);

        internal DailyResult(ManualFloor floor, int day, long opening, DailyCosts costs,
            IReadOnlyDictionary<string, int> hiredOn = null, bool deferred = false, bool recovered = false)
        {
            if (!floor.Finished || floor.ReloadRequired || !floor.AllArrived)
                throw new InvalidOperationException("営業と精算を完了してください。");

            var ids = new HashSet<Guid>();
            var entries = new List<DailyVisit>();
            foreach (var visit in floor.Visits)
            {
                if (visit.Id == Guid.Empty || !ids.Add(visit.Id))
                    throw new InvalidOperationException("来店IDが空または重複しています。");
                entries.Add(new DailyVisit(visit, floor.Schedule));
            }

            HiredOn = hiredOn;
            Deferred = deferred;
            RecoveredBeforeOpening = recovered;
            Schedule = floor.Schedule;
            if (Schedule != null)
                NextFatigue = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(
                    Schedule.Shifts.ToDictionary(p => p.Key, p => p.Value.NextFatigue(
                        entries.Count(v => v.Employee == p.Key && v.Status == VisitStatus.Completed),
                        entries.Where(v => v.Employee == p.Key).Sum(v => v.ExtensionSteps)), StringComparer.Ordinal));
            Day = day;
            Seats = floor.SeatCount;
            Seed = floor.DaySeed;
            Opening = opening;
            Costs = costs;
            Visits = entries.AsReadOnly();
            Sales = entries.Sum(v => (long)(v.Paid ?? 0));
            Closing = checked(opening + Net);
        }
    }

    // One instance per business. Only completed days affect the balance.
    internal sealed class DailyLedger
    {
        public const long BasicCost = 300;
        public const long DefaultHirePrice = 3000;
        public const long DebtLimit = 1500;
        private readonly List<DailyResult> history = new List<DailyResult>();
        private readonly long initial;
        private ManualFloor current;
        private DailyResult posted;
        private DailyCosts costs;

        private readonly HashSet<string> eligible;
        public long HirePrice { get; }
        private bool deferred;
        private bool recovered;
        internal bool Deferred => deferred;
        public IReadOnlyDictionary<string, int> HiredOn { get; private set; }
        public IEnumerable<string> Candidates => eligible == null ? Enumerable.Empty<string>() :
            eligible.Where(id => !HiredOn.ContainsKey(id)).OrderBy(id => id, StringComparer.Ordinal);

        // Supply only package employees with playable interactions.
        public DailyLedger(IEnumerable<string> candidates, IEnumerable<string> starters,
            long hirePrice = DefaultHirePrice) : this(2500)
        {
            if (hirePrice <= 0 || hirePrice > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(hirePrice));
            HirePrice = hirePrice;
            eligible = new HashSet<string>(candidates, StringComparer.Ordinal);
            var roster = starters.ToDictionary(id => id, id => 1, StringComparer.Ordinal);
            if (eligible.Any(string.IsNullOrWhiteSpace) || roster.Count < 1 || roster.Count > 4 ||
                !eligible.IsSupersetOf(roster.Keys))
                throw new ArgumentException("初期在籍者または雇用候補が不正です。");
            HiredOn = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(roster);
        }

        public DailyLedger(long initial = 1000)
        {
            this.initial = initial;
            History = history.AsReadOnly();
        }

        public IReadOnlyList<DailyResult> History { get; }
        public long Balance => history.Count == 0 ? initial : history[history.Count - 1].Closing;
        public long TotalSales => history.Sum(d => d.Sales);
        public long TotalExpenses => history.Sum(d => d.Expenses);
        public long TotalNet => TotalSales - TotalExpenses;
        public int NextDay => checked(history.Count + 1);
        public uint NextSeed => unchecked(2u + (uint)history.Count);

        public DailyCosts CurrentCosts => costs;
        public bool OwnsWaitingArea => costs.Maintenance != 0;

        public DailyCosts Quote(bool buy) => eligible == null ? new DailyCosts(OwnsWaitingArea, buy) :
            throw new InvalidOperationException("勤務表が必要です。");

        public DailyCosts Quote(WorkSchedule schedule, bool buy = false)
        {
            if (eligible == null || schedule == null || schedule.RequiresRecovery ||
                (current != null && posted == null) || !eligible.IsSupersetOf(schedule.Shifts.Keys) ||
                HiredOn.Keys.Any(id => !schedule.Shifts.ContainsKey(id)))
                throw new InvalidOperationException("在籍者または勤務表が不正です。");

            var previous = posted?.NextFatigue;
            bool recovery = previous != null && previous.Values.All(x => x == EmployeeShift.Limit)
                && schedule.Shifts.Count == HiredOn.Count;
            foreach (var p in schedule.Shifts)
            {
                int expected = previous != null && previous.TryGetValue(p.Key, out int x) ? x : 0;
                if (recovery) expected -= EmployeeShift.Recovery;
                if (p.Value.Fatigue != expected)
                    throw new InvalidOperationException("朝の疲労が一致しません。");
            }
            long hiring = checked((schedule.Shifts.Count - HiredOn.Count) * HirePrice);
            return new DailyCosts(OwnsWaitingArea, buy, schedule, hiring);
        }

        // Explicit last resort: one early shift, no investment, at most two consecutive advances.
        public bool CanDefer(WorkSchedule schedule)
        {
            var quote = Quote(schedule);
            return quote.Hiring == 0 && quote.Wages == DailyCosts.Pay(ShiftKind.Early) &&
                Balance < quote.Total && Balance - quote.Total >= -DebtLimit &&
                !(history.Count >= 2 && posted.Deferred && history[history.Count - 2].Deferred);
        }

        public void Open(ManualFloor floor, bool buy = false, bool defer = false)
        {
            if (floor == null || floor.Revision != 0 || floor.DaySeed != NextSeed ||
                floor.Finished || floor.ReloadRequired || (current != null && posted == null))
                throw new InvalidOperationException("新しい営業日を開始できません。");
            var next = eligible == null ? Quote(buy) : Quote(floor.Schedule, buy);
            bool funded = defer ? eligible != null && !buy && CanDefer(floor.Schedule) : next.Shortfall(Balance) == 0;
            if (!funded ||
                floor.WaitingCapacity != next.Capacity || floor.WaitingPatience != 4)
                throw new InvalidOperationException("開店資金または待合条件が不正です。");
            if (eligible != null)
            {
                var roster = floor.Schedule.Shifts.Keys.ToDictionary(id => id,
                    id => HiredOn.TryGetValue(id, out int day) ? day : NextDay, StringComparer.Ordinal);
                HiredOn = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(roster);
            }
            recovered = eligible != null && posted != null && next.Hiring == 0 &&
                posted.NextFatigue.Values.All(x => x == EmployeeShift.Limit);
            deferred = defer;
            costs = next;
            current = floor;
            posted = null;
        }

        public DailyResult Close(ManualFloor floor, Action<DailyResult> persist = null)
        {
            if (floor == null || floor != current)
                throw new InvalidOperationException("対象の営業日が異なります。");
            if (posted != null) return posted;
            var result = new DailyResult(floor, NextDay, Balance, costs, HiredOn, deferred, recovered);
            persist?.Invoke(result);
            history.Add(result);
            posted = result;
            return result;
        }
    }
}

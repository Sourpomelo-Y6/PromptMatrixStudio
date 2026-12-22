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
        public long Total => DailyLedger.BasicCost + Purchase + Maintenance;
        public int Capacity => Maintenance == 0 ? 2 : 3;

        internal DailyCosts(bool owned, bool buy)
        {
            if (owned && buy) throw new InvalidOperationException("待合は購入済みです。");
            Purchase = buy ? Price : 0;
            Maintenance = owned || buy ? Upkeep : 0;
        }

        public long Shortfall(long balance) => Purchase == 0 || balance >= Total ? 0 : checked(Total - balance);
    }

    internal sealed class DailyResult
    {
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

        internal DailyResult(ManualFloor floor, int day, long opening, DailyCosts costs)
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
        private readonly List<DailyResult> history = new List<DailyResult>();
        private readonly long initial;
        private ManualFloor current;
        private DailyResult posted;
        private DailyCosts costs;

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

        public DailyCosts Quote(bool buy) => new DailyCosts(OwnsWaitingArea, buy);

        public void Open(ManualFloor floor, bool buy = false)
        {
            if (floor == null || floor.Revision != 0 || floor.DaySeed != NextSeed ||
                floor.Finished || floor.ReloadRequired || (current != null && posted == null))
                throw new InvalidOperationException("新しい営業日を開始できません。");
            var next = Quote(buy);
            if (next.Shortfall(Balance) != 0 || floor.WaitingCapacity != next.Capacity || floor.WaitingPatience != 4)
                throw new InvalidOperationException("購入資金または待合条件が不正です。");
            costs = next;
            current = floor;
            posted = null;
        }

        public DailyResult Close(ManualFloor floor, Action<DailyResult> persist = null)
        {
            if (floor == null || floor != current)
                throw new InvalidOperationException("対象の営業日が異なります。");
            if (posted != null) return posted;
            var result = new DailyResult(floor, NextDay, Balance, costs);
            persist?.Invoke(result);
            history.Add(result);
            posted = result;
            return result;
        }
    }
}

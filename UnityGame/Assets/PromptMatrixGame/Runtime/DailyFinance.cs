using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class ManualFloor
    {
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

        internal DailyVisit(FloorVisit visit)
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

    internal sealed class DailyResult
    {
        public int Day { get; }
        public int Seats { get; }
        public uint Seed { get; }
        public long Opening { get; }
        public long Sales { get; }
        public long Expenses { get; }
        public long Net => Sales - Expenses;
        public long Closing { get; }
        public IReadOnlyList<DailyVisit> Visits { get; }
        public int Count(VisitStatus status) => Visits.Count(v => v.Status == status);

        internal DailyResult(ManualFloor floor, int day, long opening, long expenses)
        {
            if (!floor.Finished || floor.ReloadRequired || !floor.AllArrived)
                throw new InvalidOperationException("営業と精算を完了してください。");

            var ids = new HashSet<Guid>();
            var entries = new List<DailyVisit>();
            foreach (var visit in floor.Visits)
            {
                if (visit.Id == Guid.Empty || !ids.Add(visit.Id))
                    throw new InvalidOperationException("来店IDが空または重複しています。");
                entries.Add(new DailyVisit(visit));
            }

            Day = day;
            Seats = floor.SeatCount;
            Seed = floor.DaySeed;
            Opening = opening;
            Expenses = expenses;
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

        public void Open(ManualFloor floor)
        {
            if (floor == null || floor.Revision != 0 || floor.DaySeed != NextSeed ||
                floor.Finished || floor.ReloadRequired || (current != null && posted == null))
                throw new InvalidOperationException("新しい営業日を開始できません。");
            current = floor;
            posted = null;
        }

        public DailyResult Close(ManualFloor floor, Action<DailyResult> persist = null)
        {
            if (floor == null || floor != current)
                throw new InvalidOperationException("対象の営業日が異なります。");
            if (posted != null) return posted;
            var result = new DailyResult(floor, NextDay, Balance, BasicCost);
            persist?.Invoke(result);
            history.Add(result);
            posted = result;
            return result;
        }
    }
}

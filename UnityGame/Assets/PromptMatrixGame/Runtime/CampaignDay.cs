using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    // One snapshot per morning. The base advice is fixed before any manual edits.
    internal sealed class CampaignDay
    {
        private readonly DailyLedger book;
        private readonly OpeningConditions morning;
        private readonly string[] guests;
        private readonly int seats;
        private readonly CampaignMorning snapshot;
        public ArrivalPlan Natural { get; }
        public StaffingAdvice BaseAdvice { get; }
        public CampaignCalendar Calendar => snapshot.Calendar;
        public bool EventUsesGeneralPool => snapshot.EventUsesGeneralPool;
        public bool SuggestSpread { get; }
        public string ExtraEmployee { get; }

        public CampaignDay(DailyLedger book, uint businessSeed, ArrivalPlan natural,
            OpeningConditions morning, IEnumerable<string> roster, int seats,
            Equipment purchases = Equipment.None, IEnumerable<string> hires = null)
        {
            if (natural.Day != book.NextDay || morning.Day != book.NextDay ||
                book.Customers != morning.Customers)
                throw new InvalidOperationException("集客の朝と営業日が一致しません。");
            this.book = book;
            this.morning = morning;
            this.seats = seats;
            guests = roster.ToArray();
            Natural = natural;
            BaseAdvice = StaffingAdvice.Create(book, StaffingPolicy.Forecast, seats, natural.Kind,
                guests, morning, purchases, hires);
            int capacity = BaseAdvice.Costs.Has(Equipment.FifthSeat) ? 5 : seats;
            snapshot = CampaignMorning.FromHistory(businessSeed, natural, guests, morning, book.History,
                capacity, BaseAdvice);
            if (capacity == 3 && natural.Kind == ArrivalKind.Quiet)
            {
                ExtraEmployee = BaseAdvice.Schedule.Shifts
                    .Where(p => p.Value.Kind == ShiftKind.Off && p.Value.Fatigue < EmployeeShift.Limit)
                    .OrderBy(p => p.Value.Fatigue).ThenBy(p => p.Key, StringComparer.Ordinal)
                    .Select(p => p.Key).FirstOrDefault();
            }
            int early = natural.Times.Count(t => t < EmployeeShift.Changeover);
            int late = natural.Times.Count - early;
            SuggestSpread = ExtraEmployee != null || (capacity >= 4 &&
                (2 * Math.Min(capacity, BaseAdvice.EarlyCount) - early >= 2 ||
                 2 * Math.Min(capacity, BaseAdvice.LateCount) - late >= 2));
        }

        public Offer Select(CampaignAd ad, bool participate = false, bool spread = false) =>
            new Offer(this, ad, participate, spread);

        internal sealed class Offer
        {
            private readonly CampaignDay day;
            public CampaignPlan Plan { get; }

            internal Offer(CampaignDay day, CampaignAd ad, bool participate, bool spread)
            {
                this.day = day;
                Plan = day.snapshot.Preview(ad, participate, spread);
            }

            private void RequireCurrent()
            {
                if (day.book.NextDay != Plan.Natural.Day || day.book.Customers != day.morning.Customers)
                    throw new InvalidOperationException("前日の集客案は使用できません。");
            }

            // Explicitly allow purchases and hires to change without rerolling the arrivals.
            public StaffingAdvice Suggest(StaffingPolicy policy, Equipment purchases,
                IEnumerable<string> hires = null)
            {
                RequireCurrent();
                return StaffingAdvice.Create(day.book, policy, day.seats, Plan.StaffingKind,
                    day.guests, day.morning, purchases, hires, Plan.Charge);
            }

            // Planned shifts only. An employee may still be occupied at the actual arrival.
            public (int Early, int Late, int RequestsOffShift) Demand(WorkSchedule schedule)
            {
                int early = 0, unavailable = 0;
                foreach (var visit in Plan.Arrivals)
                {
                    if (visit.Time < EmployeeShift.Changeover) early++;
                    if (visit.Preferred != null &&
                        (!schedule.Shifts.TryGetValue(visit.Preferred, out var shift) ||
                         shift.StatusAt(visit.Time) != ShiftStatus.Available))
                        unavailable++;
                }
                return (early, Plan.Arrivals.Count - early, unavailable);
            }

            public (DailyCosts Costs, CampaignIssue Issue) Quote(WorkSchedule schedule, Equipment purchases)
            {
                RequireCurrent();
                var ordinary = day.book.Quote(schedule, purchases);
                return (new DailyCosts(ordinary, Plan.Charge), Plan.Check(day.book.Balance, ordinary.Total));
            }

            public ManualFloor Open(WorkSchedule schedule, Equipment purchases,
                Func<string,string,string,uint,NormalPlaySessionV3> start, string[] interactions,
                Func<string,string,bool> affinity, ServicePolicy policy = ServicePolicy.Standard,
                IReadOnlyDictionary<string,TrainingPolicy> training = null, bool defer = false)
            {
                var quote = Quote(schedule, purchases);
                if (quote.Issue != CampaignIssue.None)
                    throw new InvalidOperationException("集客条件を再選択してください。 " + quote.Issue);
                var floor = Plan.Forecast.Open(schedule.Shifts.Keys, start, day.book.NextSeed, day.seats,
                    quote.Costs.Capacity, interactions, affinity, policy);
                floor.SetOpening(day.morning, OpeningConditions.RuleVersion);
                floor.SetSchedule(schedule);
                if (Plan.Total != 0)
                    floor.SetCampaign(Plan.Charge, Plan.Arrivals.Select(v => v.Source));
                day.book.Open(floor, purchases, defer, training);
                return floor;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class ManualFloor
    {
        internal CampaignCharge Campaign { get; private set; }
        internal void SetCampaign(CampaignCharge charge, IEnumerable<ArrivalSource> sources)
        {
            if (Revision != 0 || EquipmentApplied || arrivalSources != null)
                throw new InvalidOperationException("集客条件を再設定できません。");
            var copy = sources.ToArray();
            if (copy.Length != arrivals.Length) throw new ArgumentException("来店経路の件数が不正です。");
            arrivalSources = copy;
            Campaign = charge;
        }

        internal bool EquipmentApplied { get; private set; }

        // Apply only after the ledger has validated the entire opening transaction.
        internal void ApplyEquipment(DailyCosts opening)
        {
            if (Revision != 0 || EquipmentApplied) throw new InvalidOperationException();
            EquipmentApplied = true;
            if (opening.Has(Equipment.FifthSeat)) SeatCount = 5;
            if (opening.Has(Equipment.Comfort)) patience = 5;
        }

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
    // Derived during settlement and replay. Never retain the session or its random draws.
    internal sealed class PersonalityReceipt
    {
        public int Stars { get; }
        public bool Eligible { get; }
        public bool Activated { get; }
        public bool Applied { get; }
        public IReadOnlyList<int> Reactions { get; }

        internal PersonalityReceipt(FloorVisit visit, int stars)
        {
            Stars = stars;
            var p = visit.Session.Personality;
            Eligible = p.Skill switch
            {
                "start" or "focus" => true,
                "welcome" => p.Welcome,
                "comfort" => p.Regular,
                "backup" => p.Backup,
                _ => false
            };
            var ids = NormalPlayRulesV2.Reactions;
            var counts = new int[ids.Count];
            foreach (var entry in visit.History)
            {
                if (entry.Action == null) continue;
                for (int i = 0; i < counts.Length; i++)
                    if (ids[i] == entry.Action.ReactionId) { counts[i]++; break; }
                if (entry.Personality?.ActivatedSkill != null) Activated = true;
                if (entry.Personality?.SkillApplied == true) Applied = true;
            }
            Reactions = Array.AsReadOnly(counts);
        }
    }

    internal sealed class DailyVisit
    {
        public Guid Id { get; }
        public ArrivalSource Source { get; }
        public string Guest { get; }
        public VisitStatus Status { get; }
        public int? Paid { get; }
        public int Seat { get; }
        public int? SeatedAt { get; }
        public int Arrival { get; }
        public int QueuePositionAtArrival { get; }
        public int OpenSeatSteps { get; }
        public int ServiceSteps { get; }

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

        public PersonalityReceipt Personality { get; }

        internal DailyVisit(FloorVisit visit, WorkSchedule schedule = null, StaffGrowth growth = null,
            int? personalityStars = null)
        {
            Id = visit.Id;
            Source = visit.Source;
            Guest = visit.Guest;
            Status = visit.Status;
            WaitReasons = visit.WaitReasons;
            Seat = visit.Seat;
            SeatedAt = visit.SeatedAt;
            Arrival = visit.Arrival;
            QueuePositionAtArrival = visit.QueuePositionAtArrival;
            OpenSeatSteps = visit.OpenSeatSteps;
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
                        // Count switches and service after closing as well as actions.
                        ServiceSteps = visit.History.Count;
                        if (personalityStars.HasValue)
                            Personality = new PersonalityReceipt(visit, personalityStars.Value);
                        RawSatisfaction = visit.Score.Total;
                        Satisfaction = schedule == null ? RawSatisfaction.Value :
                            schedule.Shifts[Employee].AdjustSatisfaction(RawSatisfaction.Value);
                        if (growth != null) Satisfaction = growth.AdjustSatisfaction(Satisfaction.Value);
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

    [Flags]
    internal enum Equipment
    {
        None = 0,
        WaitingArea = 1,
        Comfort = 2,
        FifthSeat = 4,
        RestRoom = 8
    }

    internal enum CampaignAd { None, Flyer, Social, Regulars, Large }

    // Zero-initialized for previous formats and standalone floors.
    internal readonly struct CampaignCharge
    {
        public const int Reserve = 1500;
        public CampaignAd Ad { get; }
        public bool Spread { get; }
        public int AdCost { get; }
        public int EventCost { get; }
        public int Total => AdCost + EventCost;

        internal CampaignCharge(CampaignAd ad, bool spread, int adCost, int eventCost)
        {
            Ad = ad;
            Spread = spread;
            AdCost = adCost;
            EventCost = eventCost;
        }
    }

    internal readonly struct DailyCosts
    {
        public const long Price = 500;
        public const long Upkeep = 50;
        public Equipment Purchased { get; }
        public Equipment Owned { get; }
        public long Purchase { get; }
        public long Maintenance { get; }
        public long Retainers { get; }
        public long Wages { get; }
        public long Hiring { get; }
        public long Personnel => Retainers + Wages + Hiring;
        public CampaignCharge Campaign { get; }
        public long Total => DailyLedger.BasicCost + Purchase + Maintenance + Personnel + Campaign.Total;
        public long RequiredBalance => Campaign.Total == 0 ? Total : checked(Total + CampaignCharge.Reserve);

        internal DailyCosts(DailyCosts ordinary, CampaignCharge campaign)
        {
            this = ordinary;
            Campaign = campaign;
        }
        public bool Has(Equipment item) => (Owned & item) == item;
        public int Capacity => (Owned & Equipment.WaitingArea) == 0 ? 2 : 3;

        public static (long Price, long Upkeep) Rate(Equipment item) => item switch
        {
            Equipment.WaitingArea => (Price, Upkeep),
            Equipment.Comfort => (1800L, 20L),
            Equipment.FifthSeat => (3000L, 20L),
            Equipment.RestRoom => (800L, 5L),
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };

        internal DailyCosts(bool owned, bool buy, WorkSchedule schedule = null, long hiring = 0)
            : this(owned ? Equipment.WaitingArea : Equipment.None,
                buy ? Equipment.WaitingArea : Equipment.None, schedule, hiring, 0) { }

        internal DailyCosts(Equipment owned, Equipment buy, WorkSchedule schedule, long hiring, int priorStaff)
        {
            const Equipment all = Equipment.WaitingArea | Equipment.Comfort | Equipment.FifthSeat | Equipment.RestRoom;
            if (((owned | buy) & ~all) != 0) throw new ArgumentOutOfRangeException(nameof(buy));
            if ((owned & buy) != 0) throw new InvalidOperationException("購入済みの設備です。");
            if ((buy & Equipment.Comfort) != 0 && (owned & Equipment.WaitingArea) == 0)
                throw new InvalidOperationException("前日までに待合を拡張してください。");
            if ((buy & Equipment.FifthSeat) != 0 && priorStaff < 5)
                throw new InvalidOperationException("前日までに5人以上の在籍が必要です。");

            Campaign = default;
            Purchased = buy;
            Owned = owned | buy;
            long purchase = 0, maintenance = 0;
            for (int bit = 1; bit <= (int)Equipment.RestRoom; bit <<= 1)
            {
                var item = (Equipment)bit;
                if ((Owned & item) == 0) continue;
                var rate = Rate(item);
                if ((buy & item) != 0) purchase += rate.Price;
                maintenance += rate.Upkeep;
            }
            Purchase = purchase;
            Maintenance = maintenance;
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
            (Purchase == 0 && Personnel == 0 && Campaign.Total == 0) || balance >= RequiredBalance
                ? 0 : checked(RequiredBalance - balance);
    }

    internal sealed class DailyResult
    {
        public IReadOnlyDictionary<string, int> HiredOn { get; }
        public bool Deferred { get; }
        public bool RecoveredBeforeOpening { get; }
        public int Day { get; }
        public int Seats { get; }
        public ServicePolicy Policy { get; }
        public bool RegularsEnabled { get; }
        public int OpeningSteps { get; }
        public int FiveBusySteps { get; }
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

        public IReadOnlyDictionary<string, StaffGrowth> NextTraining { get; }
        public int ExtraActions { get; }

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
                entries.Add(new DailyVisit(visit, floor.Schedule, visit.Employee == null ? null : floor.TrainingOf(visit.Employee),
                    floor.UsesPersonality && visit.Status == VisitStatus.Completed
                        ? floor.CustomerSeating?.Affinity(visit.Employee, visit.Guest).Stars : null));
            }

            HiredOn = hiredOn;
            Deferred = deferred;
            RecoveredBeforeOpening = recovered;
            Schedule = floor.Schedule;
            if (Schedule != null)
                NextFatigue = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(
                    Schedule.Shifts.ToDictionary(p => p.Key, p => p.Value.NextFatigue(
                        entries.Count(v => v.Employee == p.Key && v.Status == VisitStatus.Completed),
                        entries.Where(v => v.Employee == p.Key).Sum(v => v.ExtensionSteps),
                        costs.Has(Equipment.RestRoom)), StringComparer.Ordinal));
            if (floor.UsesTraining)
            {
                var fatigue = new Dictionary<string, int>(StringComparer.Ordinal);
                var growth = new Dictionary<string, StaffGrowth>(StringComparer.Ordinal);
                foreach (var pair in Schedule.Shifts)
                {
                    string id = pair.Key;
                    var state = floor.TrainingOf(id);
                    fatigue.Add(id, state.AdjustFatigue(pair.Value, NextFatigue[id]));
                    growth.Add(id, state.Settle(day, pair.Value.Kind,
                        entries.Count(v => v.Employee == id),
                        entries.Count(v => v.Employee == id && v.Status == VisitStatus.Completed)));
                }
                NextFatigue = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(fatigue);
                NextTraining = new System.Collections.ObjectModel.ReadOnlyDictionary<string, StaffGrowth>(growth);
                ExtraActions = floor.ExtraActions;
            }
            Day = day;
            Seats = floor.SeatCount;
            Policy = floor.Policy;
            RegularsEnabled = floor.RegularsEnabled;
            OpeningSteps = floor.ClosingTime;
            // A seated visit advances once per open step, including interaction switches.
            if (Seats == 5)
            {
                for (int t = 0; t < OpeningSteps; t++)
                    if (entries.Count(v => v.SeatedAt <= t && t < v.SeatedAt + v.OpenSeatSteps) == 5)
                        FiveBusySteps++;
            }
            Seed = floor.DaySeed;
            Opening = opening;
            Costs = costs;
            Visits = entries.AsReadOnly();
            Sales = entries.Sum(v => (long)(v.Paid ?? 0));
            Closing = checked(opening + Net);
        }
    }

    // One instance per business. Only completed days affect the balance.
    internal interface ICustomerDay : ICustomerSeating
    {
        int Day { get; }
        string Preferred(string guest);
        void WriteDefinition(System.IO.BinaryWriter writer, string[] employees, string[] guests);
        ICustomerDay Next(DailyResult result);
    }

    internal sealed partial class DailyLedger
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
        public bool EquipmentEnabled { get; }
        private bool posting;
        private bool deferred;
        private bool recovered;
        internal bool Deferred => deferred;
        public IReadOnlyDictionary<string, int> HiredOn { get; private set; }
        public IEnumerable<string> Candidates => eligible == null ? Enumerable.Empty<string>() :
            eligible.Where(id => !HiredOn.ContainsKey(id)).OrderBy(id => id, StringComparer.Ordinal);

        private readonly IReadOnlyDictionary<string, StaffGrowth> initialTraining;
        public ICustomerDay Customers { get; private set; }
        public bool UsesTraining => initialTraining != null;
        public StaffGrowth TrainingOf(string id)
        {
            if (!UsesTraining) throw new InvalidOperationException();
            if (current != null && posted == null && HiredOn.ContainsKey(id)) return current.TrainingOf(id);
            return posted != null && posted.NextTraining.TryGetValue(id, out var state) ? state : initialTraining[id];
        }

        // Supply only package employees with playable interactions.
        public DailyLedger(IEnumerable<string> candidates, IEnumerable<string> starters,
            long hirePrice = DefaultHirePrice, bool equipmentEnabled = false,
            bool trainingEnabled = false, IReadOnlyDictionary<string, StaffTalent> talents = null,
            ICustomerDay customers = null) : this(2500)
        {
            if (hirePrice <= 0 || hirePrice > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(hirePrice));
            if (customers != null && (!trainingEnabled || customers.Day != 1))
                throw new ArgumentException(nameof(customers));
            Customers = customers;
            HirePrice = hirePrice;
            EquipmentEnabled = equipmentEnabled;
            if (trainingEnabled)
            {
                initialTraining = StaffGrowth.Candidates(candidates, talents);
                candidates = initialTraining.Keys;
            }
            else if (talents != null) throw new ArgumentException(nameof(talents));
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
        public Equipment Owned => costs.Owned;
        // Morning recovery precedes purchases. Individual days off use today's opening costs.
        internal int MorningRecovery => EmployeeShift.RecoveryAmount(costs.Has(Equipment.RestRoom));
        public bool OwnsWaitingArea => (Owned & Equipment.WaitingArea) != 0;

        public DailyCosts Quote(bool buy) => eligible == null ? new DailyCosts(OwnsWaitingArea, buy) :
            throw new InvalidOperationException("勤務表が必要です。");

        public DailyCosts Quote(WorkSchedule schedule, bool buy = false) =>
            Quote(schedule, buy ? Equipment.WaitingArea : Equipment.None);

        public DailyCosts Quote(WorkSchedule schedule, Equipment purchases)
        {
            if (!EquipmentEnabled && (purchases & ~Equipment.WaitingArea) != 0)
                throw new InvalidOperationException("この経営では追加設備を購入できません。");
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
                if (recovery) expected -= MorningRecovery;
                if (p.Value.Fatigue != expected)
                    throw new InvalidOperationException("朝の疲労が一致しません。");
            }
            long hiring = checked((schedule.Shifts.Count - HiredOn.Count) * HirePrice);
            return new DailyCosts(Owned, purchases, schedule, hiring, HiredOn.Count);
        }

        // Explicit last resort: one early shift, no investment, at most two consecutive advances.
        public bool CanDefer(WorkSchedule schedule)
        {
            var quote = Quote(schedule);
            return quote.Hiring == 0 && quote.Wages == DailyCosts.Pay(ShiftKind.Early) &&
                Balance < quote.Total && Balance - quote.Total >= -DebtLimit &&
                !(history.Count >= 2 && posted.Deferred && history[history.Count - 2].Deferred);
        }

        public void Open(ManualFloor floor, bool buy = false, bool defer = false) =>
            Open(floor, buy ? Equipment.WaitingArea : Equipment.None, defer);

        public void Open(ManualFloor floor, Equipment purchases, bool defer = false,
            IReadOnlyDictionary<string, TrainingPolicy> policies = null)
        {
            if (eligible == null && (purchases & ~Equipment.WaitingArea) != 0)
                throw new InvalidOperationException("この経営では追加設備を購入できません。");
            if (floor == null || floor.Revision != 0 || floor.DaySeed != NextSeed ||
                floor.Finished || floor.ReloadRequired || (current != null && posted == null))
                throw new InvalidOperationException("新しい営業日を開始できません。");
            var next = eligible == null ? Quote(purchases == Equipment.WaitingArea) : Quote(floor.Schedule, purchases);
            if (floor.Campaign.Total != 0)
            {
                if (defer) throw new InvalidOperationException("集客費は繰り延べできません。");
                next = new DailyCosts(next, floor.Campaign);
            }
            bool funded = defer ? eligible != null && purchases == Equipment.None && CanDefer(floor.Schedule) : next.Shortfall(Balance) == 0;
            if (!funded || floor.EquipmentApplied ||
                floor.WaitingCapacity != next.Capacity || floor.WaitingPatience != 4)
                throw new InvalidOperationException("開店資金または待合条件が不正です。");
            if (floor.CustomerSeating != Customers || (Customers != null && !floor.RegularsEnabled))
                throw new InvalidOperationException("顧客の朝の条件が一致しません。");
            floor.CheckCustomerRoster();
            if (floor.UsesTraining || (!UsesTraining && policies != null)) throw new InvalidOperationException();
            if (UsesTraining)
            {
                var opening = floor.Schedule.Shifts.Keys.ToDictionary(id => id, TrainingOf, StringComparer.Ordinal);
                if (policies != null)
                    foreach (var pair in policies)
                    {
                        if (!opening.TryGetValue(pair.Key, out var state)) throw new ArgumentException(nameof(policies));
                        opening[pair.Key] = state.WithPolicy(pair.Value);
                    }
                floor.SetTraining(opening);
            }
            if (eligible != null)
            {
                var roster = floor.Schedule.Shifts.Keys.ToDictionary(id => id,
                    id => HiredOn.TryGetValue(id, out int day) ? day : NextDay, StringComparer.Ordinal);
                HiredOn = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(roster);
            }
            recovered = eligible != null && posted != null && next.Hiring == 0 &&
                posted.NextFatigue.Values.All(x => x == EmployeeShift.Limit);
            if (EquipmentEnabled) floor.ApplyEquipment(next);
            deferred = defer;
            costs = next;
            current = floor;
            posted = null;
        }

        partial void OnSettlement(DailyResult result);

        public DailyResult Close(ManualFloor floor, Action<DailyResult> persist = null)
        {
            if (floor == null || floor != current)
                throw new InvalidOperationException("対象の営業日が異なります。");
            if (posted != null) return posted;
            if (posting) throw new InvalidOperationException("精算を保存中です。");
            var result = new DailyResult(floor, NextDay, Balance, costs, HiredOn, deferred, recovered);
            var tomorrow = Customers?.Next(result);
            posting = true;
            try { persist?.Invoke(result); }
            finally { posting = false; }
            history.Add(result);
            Customers = tomorrow;
            posted = result;
            OnSettlement(result);
            return result;
        }
    }
}

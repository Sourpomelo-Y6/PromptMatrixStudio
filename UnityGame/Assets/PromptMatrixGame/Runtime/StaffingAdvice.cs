using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal enum StaffingPolicy { Forecast, Rest, Sales, Economy, Regulars, Previous }

    internal sealed partial class BusinessSave
    {
        public ArrivalKind Tomorrow
        {
            get
            {
                if (block == null) throw new InvalidOperationException("来店予測がありません。");
                int index = CurrentPlan.Day + 1 - block.FirstDay;
                return index == block.Days.Count ? block.Next().Days[0] : block.Days[index];
            }
        }

        // A preview never writes a draft, hires an employee or commits a purchase.
        public StaffingAdvice Suggest(StaffingPolicy policy, int seats, bool buy = false,
            IEnumerable<string> hires = null) =>
            Suggest(policy, seats, buy ? Equipment.WaitingArea : Equipment.None, hires);

        public StaffingAdvice Suggest(StaffingPolicy policy, int seats, Equipment buy,
            IEnumerable<string> hires = null)
        {
            Require(UsesStaffing && Phase == BusinessPhase.Preparing);
            return StaffingAdvice.Create(book, policy, seats, CurrentCampaign?.StaffingKind ?? CurrentPlan.Kind,
                roster, Opening, buy, hires, CurrentCampaign?.Charge ?? default);
        }
    }

    internal sealed class StaffingAdvice
    {
        public WorkSchedule Schedule { get; }
        public DailyCosts Costs { get; }
        public long Shortfall { get; }
        public bool CanDefer { get; }
        public string Reason { get; }
        public IReadOnlyDictionary<string, int> Regulars { get; }
        public int EarlyCount => Schedule.Shifts.Values.Count(s => s.StatusAt(0) == ShiftStatus.Available);
        public int LateCount => Schedule.Shifts.Values.Count(s => s.StatusAt(8) == ShiftStatus.Available);
        public bool ExtensionPossible => Schedule.Shifts.Values.Any(s => s.Kind == ShiftKind.Early);

        private StaffingAdvice(DailyLedger book, WorkSchedule schedule, Equipment buy,
            IReadOnlyDictionary<string,int> regulars, string reason, CampaignCharge campaign)
        {
            Schedule = schedule;
            Costs = new DailyCosts(book.Quote(schedule, buy), campaign);
            Shortfall = Costs.Shortfall(book.Balance);
            CanDefer = campaign.Total == 0 && buy == Equipment.None && Shortfall > 0 && book.CanDefer(schedule);
            Regulars = regulars;
            Reason = reason;
        }

        // Apply multiple changes together so a one-person shift can be reassigned atomically.
        public WorkSchedule Edit(IReadOnlyDictionary<string, ShiftKind> changes)
        {
            if (changes.Keys.Any(id => !Schedule.Shifts.ContainsKey(id)))
                throw new ArgumentException("勤務表にいない担当です。", nameof(changes));
            return new WorkSchedule(Schedule.Shifts.ToDictionary(p => p.Key, p =>
                changes.TryGetValue(p.Key, out var kind) ? new EmployeeShift(kind, p.Value.Fatigue) : p.Value));
        }

        internal static StaffingAdvice Create(DailyLedger book, StaffingPolicy policy, int seats,
            ArrivalKind kind, IEnumerable<string> guests, OpeningConditions morning, bool buy = false,
            IEnumerable<string> hires = null) =>
            Create(book, policy, seats, kind, guests, morning,
                buy ? Equipment.WaitingArea : Equipment.None, hires);

        internal static StaffingAdvice Create(DailyLedger book, StaffingPolicy policy, int seats,
            ArrivalKind kind, IEnumerable<string> guests, OpeningConditions morning, Equipment buy,
            IEnumerable<string> hires = null, CampaignCharge campaign = default)
        {
            // seats is the base floor configuration, before opening purchases.
            if (seats < 2 || seats > 4) throw new ArgumentOutOfRangeException(nameof(seats));
            if (!Enum.IsDefined(typeof(StaffingPolicy), policy)) throw new ArgumentOutOfRangeException(nameof(policy));
            var previous = book.History.LastOrDefault();
            var ids = book.HiredOn.Keys.Concat(hires ?? Array.Empty<string>()).ToArray();
            bool recover = previous != null && ids.Length == book.HiredOn.Count &&
                previous.NextFatigue.Values.All(x => x == EmployeeShift.Limit);
            int Fatigue(string id) => recover ? EmployeeShift.Limit - book.MorningRecovery :
                previous != null && previous.NextFatigue.TryGetValue(id, out int value) ? value : 0;

            var preferences = guests.Distinct(StringComparer.Ordinal).Select(morning.Preferred)
                .Where(id => id != null).ToLookup(id => id, StringComparer.Ordinal);
            var counts = new ReadOnlyDictionary<string,int>(ids.ToDictionary(id => id, id => preferences[id].Count()));
            var chosen = ids.ToDictionary(id => id, id => ShiftKind.Off, StringComparer.Ordinal);
            var pool = ids.Where(id => Fatigue(id) < EmployeeShift.Limit)
                .OrderByDescending(id => policy == StaffingPolicy.Regulars ? counts[id] : 0)
                .ThenBy(Fatigue).ThenBy(id => id, StringComparer.Ordinal).ToArray();
            bool fifth = ((book.Owned | buy) & Equipment.FifthSeat) != 0;
            if (fifth) seats = policy == StaffingPolicy.Forecast && kind == ArrivalKind.Busy ? 5 : 4;
            int limit = Math.Min(seats, pool.Length);
            string reason;
            if (policy == StaffingPolicy.Previous)
            {
                if (previous == null) throw new InvalidOperationException("前日の勤務表がありません。");
                reason = "前日の勤務を複製。追加雇用者は休日。";
                foreach (var pair in previous.Schedule.Shifts)
                {
                    if (Fatigue(pair.Key) == EmployeeShift.Limit && pair.Value.Kind != ShiftKind.Off)
                        reason += $" {pair.Key} は要休養のため休日。";
                    else chosen[pair.Key] = pair.Value.Kind;
                }
                if (chosen.Values.All(s => s == ShiftKind.Off))
                {
                    chosen[pool[0]] = ShiftKind.FullDay;
                    reason += $" 勤務者がいないため {pool[0]} を終日勤務に変更。";
                }
            }
            else
            {
                switch (policy)
                {
                    case StaffingPolicy.Economy:
                        limit = Math.Min(limit, 2);
                        reason = "手当を抑えるため終日勤務を最大2人に制限。";
                        break;
                    case StaffingPolicy.Rest:
                        limit = Math.Min(limit, Math.Max(1, pool.Count(id => Fatigue(id) < 60)));
                        reason = "疲労60以上を休ませ、全員が疲れている場合は最も疲労が低い1人を選択。";
                        break;
                    case StaffingPolicy.Sales:
                        reason = "席数まで終日勤務を確保し、接客機会を優先。";
                        break;
                    case StaffingPolicy.Regulars:
                        // Keep requested employees available. Rotate a tired backup before the whole team hits the limit.
                        if (counts.Values.Any(n => n > 0))
                            while (limit > 2 && counts[pool[limit-1]] == 0 && Fatigue(pool[limit-1]) >= 60)
                                limit--;
                        reason = "希望する常連が多い順に終日勤務。希望がある日は指名のない疲労60以上の担当を3人目以降から外す。";
                        break;
                    default:
                        limit = Math.Min(limit, kind == ArrivalKind.Quiet ? 2 :
                            Math.Max(2, pool.Count(id => Fatigue(id) < 60)));
                        reason = kind == ArrivalKind.Quiet ? "閑散のため最大2人で営業。" :
                            "予測に合わせ、3人目以降は疲労60未満から選択。";
                        break;
                }
                foreach (var id in pool.Take(limit)) chosen[id] = ShiftKind.FullDay;
                if (policy == StaffingPolicy.Forecast && limit == 4)
                {
                    if (kind == ArrivalKind.Early)
                    {
                        chosen[pool[3]] = ShiftKind.Early;
                        reason += " 前半集中のため4人目は前半勤務。接客中は延長。";
                    }
                    if (kind == ArrivalKind.Late)
                    {
                        chosen[pool[3]] = ShiftKind.Late;
                        reason += " 第2波に備え4人目は後半勤務。開店直後は3人。";
                    }
                }
            }
            if (fifth && policy == StaffingPolicy.Forecast)
                reason += kind == ArrivalKind.Busy ? " 混雑日のため最大5人で編成。" : " 混雑日以外は最大4人で編成。";
            if (recover) reason += " 全員要休養のため休業回復後の疲労で編成。";
            WorkSchedule Build() => new WorkSchedule(chosen.ToDictionary(p => p.Key,
                p => new EmployeeShift(p.Value, Fatigue(p.Key))));
            var schedule = Build();
            if (policy == StaffingPolicy.Economy &&
                new DailyCosts(book.Quote(schedule, buy), campaign).Shortfall(book.Balance) > 0)
            {
                foreach (var id in pool) chosen[id] = ShiftKind.Off;
                chosen[pool[0]] = ShiftKind.Early;
                schedule = Build();
                reason += " 資金不足のため前半1人の最低費用を提示。";
            }
            return new StaffingAdvice(book, schedule, buy, counts, reason, campaign);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PromptMatrixGame.Rules
{
    internal enum StaffTalent : byte { Service, Speed, Stamina, Generalist }
    internal enum TrainingPolicy : byte { Balanced, Service, Speed, Stamina }

    internal sealed class StaffAbility
    {
        public const int Initial = 20;
        public const int Maximum = 100;
        public const int Units = 10000;
        public int Level { get; }
        public int Points { get; }
        public int Remaining => Level == Maximum ? 0 : Cost(Level) - Points;

        private static int Cost(int level) => (10 + level - Initial) * Units;

        public StaffAbility(int level = Initial, int points = 0)
        {
            if (level < Initial || level > Maximum) throw new ArgumentOutOfRangeException(nameof(level));
            if (points < 0 || (level == Maximum ? points != 0 : points >= Cost(level)))
                throw new ArgumentOutOfRangeException(nameof(points));
            Level = level;
            Points = points;
        }

        internal StaffAbility Earn(int units)
        {
            if (units < 0) throw new ArgumentOutOfRangeException(nameof(units));
            if (units == 0 || Level == Maximum) return this;
            long total = (long)Points + units;
            int level = Level;
            while (level < Maximum && total >= Cost(level))
            {
                total -= Cost(level);
                level++;
            }
            return new StaffAbility(level, level == Maximum ? 0 : (int)total);
        }
    }

    // Immutable snapshots. Publish the new snapshot only after settlement succeeds.
    internal sealed class StaffGrowth
    {
        public const int DailyLimit = 20;
        public const int SpeedThreshold = 800;
        public string Employee { get; }
        public StaffTalent Talent { get; }
        public TrainingPolicy Policy { get; }
        public StaffAbility Service { get; }
        public StaffAbility Speed { get; }
        public StaffAbility Stamina { get; }
        public int SpeedCredit { get; }
        public int LastSettledDay { get; }

        private StaffGrowth(string employee, StaffTalent talent, TrainingPolicy policy,
            StaffAbility service, StaffAbility speed, StaffAbility stamina, int credit, int day)
        {
            Employee = employee;
            Talent = talent;
            Policy = policy;
            Service = service;
            Speed = speed;
            Stamina = stamina;
            SpeedCredit = credit;
            LastSettledDay = day;
        }

        // Resolve once in original candidate order, including candidates not hired yet.
        public static IReadOnlyDictionary<string, StaffGrowth> Candidates(IEnumerable<string> ids,
            IReadOnlyDictionary<string, StaffTalent> specified = null)
        {
            if (ids == null) throw new ArgumentNullException(nameof(ids));
            var roster = new Dictionary<string, StaffGrowth>(StringComparer.Ordinal);
            var initial = new StaffAbility();
            foreach (string id in ids)
            {
                if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(nameof(ids));
                var talent = (StaffTalent)(roster.Count % 4);
                if (specified != null && specified.TryGetValue(id, out var value)) talent = value;
                if (talent > StaffTalent.Generalist) throw new ArgumentOutOfRangeException(nameof(specified));
                roster.Add(id, new StaffGrowth(id, talent, TrainingPolicy.Balanced, initial, initial, initial, 0, 0));
            }
            if (roster.Count == 0) throw new ArgumentException(nameof(ids));
            if (specified != null)
                foreach (string id in specified.Keys)
                    if (!roster.ContainsKey(id)) throw new ArgumentException(nameof(specified));
            return new ReadOnlyDictionary<string, StaffGrowth>(roster);
        }

        public StaffGrowth WithPolicy(TrainingPolicy policy)
        {
            if (policy > TrainingPolicy.Stamina) throw new ArgumentOutOfRangeException(nameof(policy));
            return new StaffGrowth(Employee, Talent, policy, Service, Speed, Stamina, SpeedCredit, LastSettledDay);
        }

        public static int Experience(ShiftKind shift, int assigned, int completed)
        {
            if (shift > ShiftKind.Late) throw new ArgumentOutOfRangeException(nameof(shift));
            if (assigned < 0 || (shift == ShiftKind.Off && assigned != 0))
                throw new ArgumentOutOfRangeException(nameof(assigned));
            if (completed < 0 || completed > assigned) throw new ArgumentOutOfRangeException(nameof(completed));
            if (shift == ShiftKind.Off) return 0;
            return (int)Math.Min(DailyLimit, (shift == ShiftKind.FullDay ? 8L : 5L) + assigned + 2L * completed);
        }

        public StaffGrowth Settle(int day, ShiftKind shift, int assigned, int completed)
        {
            int xp = Experience(shift, assigned, completed);
            if (day <= 0 || day < LastSettledDay) throw new ArgumentOutOfRangeException(nameof(day));
            if (day == LastSettledDay) return this;

            StaffAbility Apply(StaffAbility ability, TrainingPolicy focus, StaffTalent specialty)
            {
                int share = Policy == TrainingPolicy.Balanced ? (focus == TrainingPolicy.Service ? 34 : 33)
                    : Policy == focus ? 60 : 20;
                int bonus = Talent == StaffTalent.Generalist ? 108 : Talent == specialty ? 125 : 100;
                return ability.Earn(xp * share * bonus);
            }

            return new StaffGrowth(Employee, Talent, Policy,
                Apply(Service, TrainingPolicy.Service, StaffTalent.Service),
                Apply(Speed, TrainingPolicy.Speed, StaffTalent.Speed),
                Apply(Stamina, TrainingPolicy.Stamina, StaffTalent.Stamina), SpeedCredit, day);
        }

        // Called only after a regular automatic step when another action is possible.
        public StaffGrowth AccumulateSpeed(out bool extra)
        {
            int credit = SpeedCredit + Speed.Level - StaffAbility.Initial;
            extra = credit >= SpeedThreshold;
            if (extra) credit -= SpeedThreshold;
            return new StaffGrowth(Employee, Talent, Policy, Service, Speed, Stamina, credit, LastSettledDay);
        }

        public int AdjustSatisfaction(int afterFatigue)
        {
            if (afterFatigue < 0 || afterFatigue > 100) throw new ArgumentOutOfRangeException(nameof(afterFatigue));
            return Math.Min(100, afterFatigue + (Service.Level - StaffAbility.Initial) / 10);
        }

        public int AdjustFatigue(EmployeeShift shift, int next)
        {
            if (shift == null) throw new ArgumentNullException(nameof(shift));
            if (next < 0 || next > EmployeeShift.Limit) throw new ArgumentOutOfRangeException(nameof(next));
            if (shift.Kind == ShiftKind.Off || next <= shift.Fatigue) return next;
            return next - Math.Min((next - shift.Fatigue) / 4, (Stamina.Level - StaffAbility.Initial) / 16);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;

public static class WorkScheduleChecks
{
    static int checks;
    static void Check(bool condition, string detail)
    {
        if (!condition) throw new Exception(detail);
        checks++;
    }

    static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { checks++; return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    static void Boundaries()
    {
        foreach (int x in Enumerable.Range(0, 101))
        {
            var level = x < 30 ? FatigueLevel.Fresh : x < 60 ? FatigueLevel.Well :
                x < 80 ? FatigueLevel.Tired : x < 100 ? FatigueLevel.Exhausted : FatigueLevel.NeedsRest;
            var off = new EmployeeShift(ShiftKind.Off, x);
            Check(off.Level == level && off.NextFatigue(0, 0) == Math.Max(0, x - 50), "rest");
            Check(off.StatusAt(0) == (x == 100 ? ShiftStatus.NeedsRest : ShiftStatus.Off), "off");
            foreach (ShiftKind kind in new[]{ShiftKind.Early, ShiftKind.Late, ShiftKind.FullDay})
            {
                if (x == 100)
                {
                    Reject<ArgumentException>(() => new EmployeeShift(kind, x));
                    continue;
                }
                var s = new EmployeeShift(kind, x);
                for (int t = 0; t <= 21; t++)
                {
                    var expected = t > 19 ? ShiftStatus.Closed :
                        kind == ShiftKind.Late && t <= 7 ? ShiftStatus.BeforeShift :
                        kind == ShiftKind.Early && t > 7 ? ShiftStatus.Ended : ShiftStatus.Available;
                    Check(s.StatusAt(t) == expected, "clock");
                }
                for (int raw = 0; raw <= 100; raw++)
                    Check(s.AdjustSatisfaction(raw) == Math.Max(0, raw - (x < 60 ? 0 : x < 80 ? 3 : 8)), "score");
                int delta = kind == ShiftKind.FullDay ? 7 : kind == ShiftKind.Early ? -1 : 2;
                for (int completed = 0; completed <= 10; completed++)
                for (int extra = 0; extra <= (kind == ShiftKind.Early ? 12 : 0); extra++)
                    Check(s.NextFatigue(completed, extra) == Math.Clamp(x + delta + 4 * completed + extra, 0, 100), "next");
                Check(s.Fatigue == x && s.Level == level, "immutable");
            }
        }
    }

    static void InvalidInputs()
    {
        var s = new EmployeeShift(ShiftKind.FullDay, 60);
        Check(s.AdjustSatisfaction(72) == 69, "skill threshold");
        Check(new EmployeeShift(ShiftKind.Early, 60).NextFatigue(0, 2) == 61, "cancelled with extension");
        Check(s.NextFatigue(int.MaxValue, 0) == 100, "overflow");
        Reject<ArgumentException>(() => new EmployeeShift((ShiftKind)255, 1));
        Reject<ArgumentException>(() => new EmployeeShift(ShiftKind.Off, -1));
        Reject<ArgumentException>(() => new EmployeeShift(ShiftKind.Off, 101));
        Reject<ArgumentException>(() => s.StatusAt(-1));
        Reject<ArgumentException>(() => s.AdjustSatisfaction(-1));
        Reject<ArgumentException>(() => s.AdjustSatisfaction(101));
        Reject<ArgumentException>(() => s.NextFatigue(-1, 0));
        Reject<ArgumentException>(() => s.NextFatigue(0, -1));
        Reject<ArgumentException>(() => s.NextFatigue(0, 1));
        var off = new EmployeeShift(ShiftKind.Off, 100);
        Reject<ArgumentException>(() => off.NextFatigue(1, 0));
        Reject<ArgumentException>(() => new WorkSchedule(null));
        var map = new Dictionary<string, EmployeeShift>();
        Reject<ArgumentException>(() => new WorkSchedule(map));
        map.Add("A", off);
        Reject<ArgumentException>(() => new WorkSchedule(map.Concat(map)));
        map.Add("B", new EmployeeShift(ShiftKind.Off, 99));
        Reject<ArgumentException>(() => new WorkSchedule(map));
        map["B"] = s;
        var day = new WorkSchedule(map);
        map.Clear();
        Check(day.Shifts.Count == 2 && !day.RequiresRecovery, "snapshot");
        Reject<InvalidOperationException>(() => day.RecoverWithoutOpening());
        Reject<ArgumentException>(() => new WorkSchedule(new Dictionary<string, EmployeeShift>{{" ", s}}));
        Reject<ArgumentException>(() => new WorkSchedule(new Dictionary<string, EmployeeShift>{{"A", null}}));
    }

    static int Simulate(int count)
    {
        int rests = 0;
        var fatigue = Enumerable.Range(1, count).ToDictionary(i => i.ToString(), i => 0);
        for (int day = 1; day <= 365; day++)
        {
            WorkSchedule Plan() => new WorkSchedule(fatigue.ToDictionary(p => p.Key, p =>
                new EmployeeShift(p.Value == 100 ? ShiftKind.Off : ShiftKind.FullDay, p.Value)));
            var plan = Plan();
            if (plan.RequiresRecovery)
            {
                rests++;
                var result = plan.RecoverWithoutOpening();
                Check(result.Count == count && result.Values.All(x => x == 50), "recovery");
                Check(plan.Shifts.Values.All(s => s.Fatigue == 100), "history");
                fatigue = result.ToDictionary(p => p.Key, p => p.Value);
                plan = Plan();
            }
            Check(!plan.RequiresRecovery && plan.Shifts.Values.All(s => s.StatusAt(0) == ShiftStatus.Available), "resume");
            fatigue = plan.Shifts.ToDictionary(p => p.Key, p => p.Value.NextFatigue(3, 0));
        }
        Check(rests == 120, "first six days, then three days per recovery");
        return rests;
    }

    public static string Run()
    {
        checks = 0;
        Boundaries();
        InvalidInputs();
        int solo = Simulate(1), pair = Simulate(2);
        return $"PASS {checks} checks, 365 days each, recoveries solo={solo} pair={pair}";
    }
}

using System;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class StaffGrowthChecks
{
    static int count;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        count++;
    }
    static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { count++; return; }
        throw new Exception("Invalid input accepted");
    }

    // Independent cumulative cost of n increases: 10 + 11 + ... + (9+n).
    static void Verify(StaffAbility ability, long total)
    {
        int n = ability.Level - 20;
        long spent = 5000L * n * (19 + n);
        Check(n >= 0 && n <= 80 && total >= spent, "level");
        if (n == 80) Check(ability.Points == 0 && ability.Remaining == 0, "maximum");
        else Check(total - spent == ability.Points && ability.Remaining > 0 &&
            ability.Points + ability.Remaining == (10 + n) * 10000, "fraction");
    }

    public static string Run()
    {
        count = 0;
        var ids = new[]{"a","b","c","d","e"};
        var roster = StaffGrowth.Candidates(ids);
        Array.Reverse(ids);
        Check(roster["e"].Talent == StaffTalent.Service && roster["b"].Talent == StaffTalent.Speed, "order");
        var overrides = new Dictionary<string,StaffTalent>{{"a",StaffTalent.Stamina}};
        var fixedRoster = StaffGrowth.Candidates(ids, overrides);
        overrides.Clear();
        Check(fixedRoster["a"].Talent == StaffTalent.Stamina, "explicit");
        Reject(()=>StaffGrowth.Candidates(new[]{"x","x"}));
        Reject(()=>StaffGrowth.Candidates(new[]{" "}));
        Reject(()=>StaffGrowth.Candidates(Array.Empty<string>()));
        Reject(()=>StaffGrowth.Candidates(ids,new Dictionary<string,StaffTalent>{{"x",StaffTalent.Speed}}));
        Reject(()=>StaffGrowth.Candidates(ids,new Dictionary<string,StaffTalent>{{"a",(StaffTalent)9}}));
        var first = roster["a"];
        Reject(()=>first.WithPolicy((TrainingPolicy)4));
        Reject(()=>first.Settle(0,ShiftKind.Off,0,0));
        Reject(()=>StaffGrowth.Experience(ShiftKind.Off,1,0));
        Reject(()=>StaffGrowth.Experience(ShiftKind.Late,1,2));
        Reject(()=>StaffGrowth.Experience((ShiftKind)4,0,0));
        Reject(()=>new StaffAbility(19));
        Reject(()=>new StaffAbility(101));
        Reject(()=>new StaffAbility(20,100000));
        Reject(()=>new StaffAbility(100,1));
        Reject(()=>new StaffAbility(20,-1));
        Check(StaffGrowth.Experience(ShiftKind.FullDay,int.MaxValue,int.MaxValue)==20,"overflow");
        for(int level=20;level<100;level++)
        {
            var near = new StaffAbility(level,(level-10)*10000-1);
            var next = near.Earn(1);
            Check(near.Remaining==1 && next.Level==level+1 && next.Points==0,"threshold");
        }
        var two = new StaffAbility(20,99999).Earn(150000);
        Check(two.Level==22 && two.Points==39999,"double");
        foreach(var shift in new[]{ShiftKind.Early,ShiftKind.Late,ShiftKind.FullDay})
        for(int assigned=0;assigned<=25;assigned++)
        for(int done=0;done<=assigned;done++)
            Check(StaffGrowth.Experience(shift,assigned,done)==Math.Min(20,
                (shift==ShiftKind.FullDay?8:5)+(assigned-done)+3*done),"daily");

        int[,] shares={{34,33,33},{60,20,20},{20,60,20},{20,20,60}};
        foreach(string id in new[]{"a","b","c","d"})
        for(int policy=0;policy<4;policy++)
        {
            var state=roster[id].WithPolicy((TrainingPolicy)policy);
            long[] totals=new long[3];
            int credit=0;
            for(int day=1;day<=1000;day++)
            {
                var before=state;
                var shift=day%7==0?ShiftKind.Off:ShiftKind.FullDay;
                int assigned=shift==ShiftKind.Off?0:day%8;
                int done=assigned/2;
                int xp=shift==ShiftKind.Off?0:Math.Min(20,8+assigned+done*2);
                state=before.Settle(day,shift,assigned,done);
                Check(state.Settle(day,shift,assigned,done)==state && before.LastSettledDay==day-1,"retry");
                Check(state.Employee==id && (int)state.Policy==policy && state.LastSettledDay==day,"identity");
                var skills=new[]{state.Service,state.Speed,state.Stamina};
                for(int i=0;i<3;i++)
                {
                    int bonus=id=="d"?108:"abc"[i]==id[0]?125:100;
                    totals[i]+=xp*shares[policy,i]*bonus;
                    Verify(skills[i],totals[i]);
                }
                Check(state.SpeedCredit==credit,"carry");
                if(assigned==0) continue;
                credit+=state.Speed.Level-20;
                var previous=state;
                state=state.AccumulateSpeed(out bool extra);
                Check(extra==(credit>=800) && state.SpeedCredit==credit%800 &&
                    previous.SpeedCredit==credit-(state.Speed.Level-20),"speed");
                credit%=800;
            }
            Reject(()=>state.Settle(999,ShiftKind.Off,0,0));
        }
        var late=first.Settle(42,ShiftKind.Early,0,0);
        Check(late.Service.Points==21250 && late.Speed.Points==16500 && first.Service.Points==0,"late hire");
        Check(late.WithPolicy(TrainingPolicy.Speed).Service==late.Service,"change");
        var max=first;
        for(int day=1;day<=1000;day++) max=max.Settle(day,ShiftKind.FullDay,4,4);
        var working=new EmployeeShift(ShiftKind.FullDay,50);
        Check(max.AdjustSatisfaction(95)==100 && max.AdjustSatisfaction(70)==78,"service");
        Check(max.AdjustFatigue(working,70)==65 && max.AdjustFatigue(working,57)==56 &&
            max.AdjustFatigue(working,49)==49 && max.AdjustFatigue(new EmployeeShift(ShiftKind.Off,50),60)==60,"fatigue");
        Check(first.AdjustFatigue(working,70)==70 && first.AdjustSatisfaction(70)==70,"initial");
        Check(max.Service.Level==100 && max.Speed.Level==100 && max.Stamina.Level==100,"saturation");
        return $"15-D passed: {count} checks, 16 x 1000 synthetic days";
    }
}

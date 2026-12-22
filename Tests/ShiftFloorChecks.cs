using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;

public static class ShiftFloorChecks
{
    static int checks;
    static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++;
    }

    static WorkSchedule Plan(EmployeeShift a, EmployeeShift b) =>
        new WorkSchedule(new Dictionary<string, EmployeeShift> {{"A", a}, {"B", b}});

    static ManualFloor Open(DailyLedger book, ServiceMode mode, int[] times, WorkSchedule plan,
        bool missing = false)
    {
        var f = new ManualFloor(new[]{"A","B"}, new[]{"guest"},
            (s,g,i,n) => new NormalPlaySessionV3(new[]{"talk"}, i, true, 2u,
                (t,a,r) => !missing, (t,a,r,v) => new NormalPlayAsset("mock","mock.png","台詞","描写")),
            book.NextSeed, schedule: times, interactions: new[]{"talk"});
        f.SetOpening(new OpeningConditions(new ServiceRecords(book.History, book.NextDay-1)), 4);
        f.SetSchedule(plan);
        book.Open(f);
        if (mode != ServiceMode.Manual) Check(f.ChangeMode(f.Revision, mode), "mode");
        return f;
    }

    static void Tick(ManualFloor f)
    {
        bool manual = f.Mode == ServiceMode.Manual;
        if (manual)
            foreach (var v in f.Occupied)
                Check(f.Reserve(f.Revision, v.Id, NormalPlayRulesV2.Match), "reserve");
        Check(f.Advance(f.Revision), "clock " + f.Time + " " + f.Error);
        if (!manual) return;
        foreach (var v in f.Occupied.ToArray())
        {
            Check(f.Read(f.Revision, v.Id), "read");
            if (v.State.Turns == 4)
                Check(f.ConfirmEnd(f.Revision, v.Id) && f.Settle(f.Revision, v.Id) != null, "settle");
        }
    }

    static DailyResult Finish(DailyLedger book, ManualFloor f)
    {
        for (int i=0; i<50 && !f.Finished; i++) Tick(f);
        Check(f.Finished, "closed");
        var day = book.Close(f);
        Check(day == book.Close(f), "idempotent");
        return day;
    }

    static void Changeover(ServiceMode mode)
    {
        var book = new DailyLedger();
        var f = Open(book, mode, new[]{6,7}, Plan(new EmployeeShift(ShiftKind.Early,60),
            new EmployeeShift(ShiftKind.Late,80)));
        for (int t=0; t<7; t++) Tick(f);
        foreach (int t in new[]{7,8})
        {
            string expected = t == 7 ? "A" : "B";
            var id = f.Queue.Single().Id;
            Check(f.Time == t && f.Recommend(id).Employee == expected, "recommend");
            if (mode != ServiceMode.Automatic)
            {
                long rev = f.Revision;
                Check(!f.Seat(rev,id,t-6,t==7?"B":"A","talk") && rev == f.Revision, "reject");
                Check(f.Seat(rev,id,t-6,expected,"talk"), "seat");
            }
            Tick(f);
        }
        Check(f.Occupied.Count()==2 && f.Visits[0].ExtensionSteps==1, "simultaneous");
        var day = Finish(book,f);
        Check(day.Visits.All(v=>v.Status==VisitStatus.Completed), "complete");
        var a=day.Visits[0];
        var b=day.Visits[1];
        Check(a.Employee=="A" && b.Employee=="B" && a.ExtensionSteps>0 && b.ExtensionSteps==0, "continuity");
        Check(a.Satisfaction==a.RawSatisfaction-3 && b.Satisfaction==b.RawSatisfaction-8, "scores");
        Check(day.Sales==f.Visits.Sum(v=>v.Score.Fee), "fee");
        Check(day.NextFatigue["A"]==63+a.ExtensionSteps && day.NextFatigue["B"]==86, "fatigue");
    }

    static void Waiting(ServiceMode mode)
    {
        foreach (bool missing in new[]{false,true})
        {
            var book = new DailyLedger();
            var f = Open(book,mode,new[]{0,6},Plan(new EmployeeShift(ShiftKind.Off,100),
                new EmployeeShift(ShiftKind.Late,0)),missing);
            while (f.Time<8)
            {
                Check(!f.CanSeat, "no eligible staff");
                Tick(f);
            }
            Check(f.Visits[0].Status==VisitStatus.Timeout, "deadline");
            if (!missing && mode != ServiceMode.Automatic)
                Check(f.Seat(f.Revision,f.Queue.Single().Id,1,"B","talk"), "after wait");
            var day = Finish(book,f);
            Check(day.Visits[1].Status==(missing?VisitStatus.Timeout:VisitStatus.Completed), "wait outcome");
            Check(day.NextFatigue["A"]==50, "rest");
        }
    }

    static void Preferences()
    {
        var full = new EmployeeShift(ShiftKind.FullDay,0);
        var off = new EmployeeShift(ShiftKind.Off,0);

        foreach(var item in new[]{
            (off,0,PreferenceFallback.DayOff),
            (new EmployeeShift(ShiftKind.Off,100),0,PreferenceFallback.NeedsRest),
            (new EmployeeShift(ShiftKind.Late,0),0,PreferenceFallback.BeforeShift),
            (new EmployeeShift(ShiftKind.Early,0),7,PreferenceFallback.ShiftEnded)})
        {
            var book = new DailyLedger();
            for(int i=0;i<3;i++)
                Finish(book,Open(book,ServiceMode.Automatic,new[]{0},Plan(full,off)));
            var f=Open(book,ServiceMode.Automatic,new[]{item.Item2},Plan(item.Item1,full));
            var v=Finish(book,f).Visits.Single();
            Check(v.Employee=="B" && v.PreferredEmployee=="A" && v.Fallback==item.Item3, "fallback "+item.Item3);
        }
    }

    static void ClosingAndCancellation()
    {
        var book = new DailyLedger();
        var full = new EmployeeShift(ShiftKind.FullDay, 0);
        var early = new EmployeeShift(ShiftKind.Early, 0);
        var f = Open(book, ServiceMode.Manual, new[]{7}, Plan(early, full));
        while (f.Time < 8) Tick(f);
        var id = f.Queue.Single().Id;
        Check(!f.Seat(f.Revision,id,1,"A","talk"), "idle off-shift");
        Check(f.Seat(f.Revision,id,1,"B","talk") && f.ConfirmEnd(f.Revision,id)
            && f.Settle(f.Revision,id) != null, "cancel");
        var cancelled = Finish(book,f);
        Check(cancelled.NextFatigue["B"] == 7 && cancelled.Visits.Single().Satisfaction == null, "cancel load");

        f = Open(book,ServiceMode.Automatic,new[]{18,19},Plan(early,full));
        while (!f.Closed) Tick(f);
        Check(!f.Finished && !f.CanSeat, "active at closing");
        var day = Finish(book,f);
        Check(day.Count(VisitStatus.Closing)==1 && day.Count(VisitStatus.Completed)==1 &&
            day.Visits[0].ExtensionSteps==0 && day.NextFatigue["B"]==11, "post-close");
    }

    static void LongRun()
    {
        var book = new DailyLedger(2500);
        var fatigue = new Dictionary<string,int>{{"A",0},{"B",0}};
        int recoveries=0;
        for (int day=1; day<=365; day++)
        {
            EmployeeShift Duty(string id) => new EmployeeShift(fatigue[id]==100 ? ShiftKind.Off :
                ShiftKind.FullDay, fatigue[id]);
            var plan = Plan(Duty("A"),Duty("B"));
            if (plan.RequiresRecovery)
            {
                fatigue = plan.RecoverWithoutOpening().ToDictionary(p=>p.Key,p=>p.Value);
                plan = Plan(Duty("A"),Duty("B"));
                recoveries++;
            }
            var f = Open(book,ServiceMode.Automatic,new[]{0,0,5,5,10,10},plan);
            var result = Finish(book,f);
            Check(result.Day==day && result.Visits.Count==6, "same day");
            foreach (var p in plan.Shifts)
            {
                int done=result.Visits.Count(v=>v.Employee==p.Key && v.Status==VisitStatus.Completed);
                int expected=p.Value.Kind==ShiftKind.Off ? 50 : Math.Min(100,fatigue[p.Key]+7+4*done);
                Check(result.NextFatigue[p.Key]==expected,"carry");
                fatigue[p.Key]=result.NextFatigue[p.Key];
            }
        }
        Check(recoveries>0 && book.History.Count==365, "recovery without extra sales");
    }

    public static string Run()
    {
        checks=0;
        foreach(ServiceMode mode in Enum.GetValues(typeof(ServiceMode)))
        {
            Changeover(mode);
            Waiting(mode);
        }
        Preferences();
        ClosingAndCancellation();
        LongRun();
        return $"PASS {checks} shift checks";
    }
}

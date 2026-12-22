using System;
using PromptMatrixStudio.Common;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class StaffingAdviceChecks
{
    private static readonly string[] Types={"A","B","C","D"};
    private static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    private static readonly string[] Guests={"match","other","third","fourth"};
    private static bool Match(string s,string g)=>g=="match" || s=="staff2";
    private static NormalPlaySessionV3 Start(string s,string g,string i,uint n)=>
        new NormalPlaySessionV3(Types,i,Match(s,g),n,
            (t,a,r)=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
            (a,b,c,d)=>new NormalPlayAsset($"{a}-{b}-{c}-{d%3+1}","mock.png","台詞","描写"));



    static int checks;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static void VerifyPeriod(PeriodSummary p)
    {
        var receipts=p.Days.SelectMany(d=>d.Visits).ToArray();
        Check(p.Personnel==p.Days.Sum(d=>d.Costs.Personnel) && p.Net==p.Days.Sum(d=>d.Net),"net");
        Check(p.PersonnelRate==(p.Sales==0?(double?)null:(double)p.Personnel/p.Sales),"rate");
        Check(p.Wages==p.Employees.Values.Sum(e=>e.Wages) &&
            p.Retainers==30*p.Employees.Values.Sum(e=>e.Shifts.Count),"pay");
        Check(p.WaitedForStaff==receipts.Count(v=>v.WaitReasons.HasFlag(WaitReason.NoStaff)) &&
            p.WaitedForSeat==receipts.Count(v=>v.WaitReasons.HasFlag(WaitReason.NoSeat)) &&
            p.WaitedForInteraction==receipts.Count(v=>v.WaitReasons.HasFlag(WaitReason.NoInteraction)),"queue");
        foreach(var pair in p.Employees)
        {
            var days=p.Days.Where(d=>d.Schedule.Shifts.ContainsKey(pair.Key)).ToArray();
            var e=pair.Value;
            Check(e.WorkDays==days.Count(d=>d.Schedule.Shifts[pair.Key].Kind!=ShiftKind.Off) &&
                e.WorkDays+e.DaysOff==days.Length,"attendance");
            Check(e.Shifts.Select(s=>s.NextFatigue).SequenceEqual(days.Select(d=>d.NextFatigue[pair.Key])),"fatigue");
            Check(e.Completed==e.Shifts.Sum(s=>s.Completed) &&
                e.Met==receipts.Count(v=>v.Status==VisitStatus.Completed && v.Employee==pair.Key &&
                    v.PreferredEmployee==pair.Key),"service");
            Check(e.ExtensionSteps==receipts.Where(v=>v.Employee==pair.Key).Sum(v=>v.ExtensionSteps),"extension");
        }
    }

    static void Compare(StreamWriter log,uint seed,StaffingPolicy policy,bool hire)
    {
        var book=new DailyLedger(Staff,Staff.Take(4));
        var plans=new List<ArrivalPlan>();
        var block=new ArrivalBlock(seed);
        for(int day=1;day<=60;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var morning=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(morning,Guests,book.History);
            plans.Add(p);
            var advice=StaffingAdvice.Create(book,policy,4,p.Kind,Guests,morning);
            if(hire && book.HiredOn.Count==4)
            {
                var option=StaffingAdvice.Create(book,policy,4,p.Kind,Guests,morning,hires:new[]{Staff[4]});
                if(option.Shortfall==0) advice=option;
            }
            var shifts=advice.Schedule;
            Check(advice.Shortfall==0 && advice.Reason.Length>0 && advice.EarlyCount>0,"funding");
            Check(advice.Regulars.Values.Sum()==Guests.Count(g=>morning.Preferred(g)!=null),"preferences");
            var f=p.Open(shifts.Shifts.Keys,Start,book.NextSeed,4,2,Types,Match);
            f.SetOpening(morning,5);
            f.SetSchedule(shifts);
            book.Open(f);
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
            while(!f.Finished) Check(f.Advance(f.Revision),"tick");
            var result=book.Close(f);
            Check(result.Expenses==advice.Costs.Total,"quote");
        }
        foreach(int window in new[]{7,30})
        foreach(ArrivalKind? kind in new ArrivalKind?[]{null,ArrivalKind.Early,ArrivalKind.Busy})
        {
            var a=new BusinessAnalysis(book.History,plans,window,kind);
            VerifyPeriod(a.Current);
            VerifyPeriod(a.Previous);
            Check(a.PersonnelChange==a.Current.Personnel-a.Previous.Personnel &&
                a.PersonnelRateChange==a.Current.PersonnelRate-a.Previous.PersonnelRate,"delta");
            if(window==30 && !kind.HasValue)
            {
                var s=a.Current;
                log.WriteLine($"{seed},{policy},{book.HiredOn.Count},{s.Net},{s.Personnel},{s.Completed},{s.Requests},{s.Met},{s.OffShiftRequests},{s.WaitedForStaff},{s.WaitedForSeat},{s.RecoveryDays}");
            }
        }
    }

    static void Preview(string root)
    {
        var id=Guid.NewGuid();
        BusinessSave Load(bool create=false)=>new BusinessSave(root,StudioStorage.ResolveDataFile,new string('d',64),
            id,(seed,n,c)=>new ManualFloor(Staff,Guests,Start,seed,n,capacity:c,interactions:Types,affinity:Match),
            create,Guests,create?(uint?)42:null,create?Staff.Take(4):null);
        var b=Load(true);
        var expected=new ArrivalBlock(42);
        for(int d=1;d<=11;d++)
        {
            if(d==11) expected=expected.Next();
            var plan=b.CurrentPlan;
            var gen=b.Generation;
            var bytes=File.ReadAllBytes(b.PathName);
            var next=d==10?expected.Next().Days[0]:expected.Days[d-expected.FirstDay+1];
            var option=b.Suggest(StaffingPolicy.Forecast,4);
            Check(b.Tomorrow==next && b.Tomorrow==next,"tomorrow");
            Check(b.Suggest(StaffingPolicy.Economy,4).EarlyCount<=2,"economy");
            if(d==1)
            {
                var hire=b.Suggest(StaffingPolicy.Forecast,4,true,new[]{Staff[4]});
                Check(hire.Shortfall>0 && b.Candidates.Single()==Staff[4],"no auto hire");
                var edited=option.Edit(new Dictionary<string,ShiftKind>{{Staff[0],ShiftKind.Off}});
                Check(option.EarlyCount==4 && b.Quote(edited).Total==option.Costs.Total-200,"edit");
            }
            else
            {
                var previous=b.Suggest(StaffingPolicy.Previous,4);
                Check(previous.Schedule.Shifts.All(p=>p.Value.Fatigue<100 || p.Value.Kind==ShiftKind.Off),"copy");
            }
            Check(b.Generation==gen && b.CurrentPlan==plan && bytes.SequenceEqual(File.ReadAllBytes(b.PathName)),"read only");
            b.SaveDraft(gen,4,option.Schedule);
            if(d==10) b=Load();
            b.OpenDraft(b.Generation);
            var f=b.Floor;
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"auto");
            while(!f.Finished) Check(f.Advance(f.Revision),"advance");
            b.Close(b.Generation);
            b.PrepareNext(b.Generation);
            Check(b.CurrentPlan.Kind==next,"forecast match");
        }
        var copy=Load();
        var before=new BusinessAnalysis(b,30).Current;
        var after=new BusinessAnalysis(copy,30).Current;
        Check(before.Visits.Select(v=>v.Receipt.WaitReasons).SequenceEqual(
            after.Visits.Select(v=>v.Receipt.WaitReasons)) && before.WaitedForStaff>0,"replay");
        VerifyPeriod(after);
    }

    static void Waiting(bool missing,int seats,int active,WaitReason expected)
    {
        var book=new DailyLedger(Staff,Staff.Take(3));
        var plan=new WorkSchedule(Staff.Take(3).Select((id,i)=>new KeyValuePair<string,EmployeeShift>(
            id,new EmployeeShift(i<active?ShiftKind.FullDay:ShiftKind.Off,0))));
        var f=new ManualFloor(plan.Shifts.Keys,Guests,(s,g,i,n)=>missing?throw new InvalidDataException():Start(s,g,i,n),
            book.NextSeed,seats,schedule:new[]{0,0,1},interactions:Types);
        f.SetOpening(new OpeningConditions(new ServiceRecords(book.History,0)),5);
        f.SetSchedule(plan);
        book.Open(f);
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"waiting");
        while(!f.Finished) Check(f.Advance(f.Revision),"waiting tick");
        var r=book.Close(f);
        Check(r.Visits.Any(v=>v.WaitReasons==expected),"reason "+expected);
        var p=new BusinessAnalysis(book.History,Array.Empty<ArrivalPlan>(),7).Current;
        VerifyPeriod(p);
        if(missing) Check(p.PersonnelRate==null && p.WaitedForInteraction==2,"zero sales");
    }

    static void Boundaries()
    {
        var book=new DailyLedger(Staff,Staff.Take(4));
        var morning=new OpeningConditions(new ServiceRecords(book.History,0));
        StaffingAdvice Forecast(ArrivalKind kind,int seats=4) =>
            StaffingAdvice.Create(book,StaffingPolicy.Forecast,seats,kind,Guests,morning);
        var early=Forecast(ArrivalKind.Early);
        var late=Forecast(ArrivalKind.Late);
        Check(early.EarlyCount==4 && early.LateCount==3 && early.ExtensionPossible &&
            early.Costs.Wages==700,"early");
        Check(late.EarlyCount==3 && late.LateCount==4 && late.Costs.Wages==730,"late");
        Check(Forecast(ArrivalKind.Quiet).EarlyCount==2 && Forecast(ArrivalKind.Busy,3).LateCount==3,"capacity");
        try { early.Edit(Staff.Take(4).ToDictionary(id=>id,id=>ShiftKind.Off)); throw new Exception("empty"); }
        catch(ArgumentException) { checks++; }

        // No assignments by choice: do not report a staff or material shortage.
        var single=new DailyLedger(Staff,Staff.Take(1));
        for(int d=0;d<5;d++)
        {
            var m=new OpeningConditions(new ServiceRecords(single.History,d));
            var a=StaffingAdvice.Create(single,StaffingPolicy.Economy,2,ArrivalKind.Normal,Guests,m);
            if(d==4) Check(a.CanDefer && a.Shortfall==50 && a.LateCount==0,"emergency quote");
            var f=new ManualFloor(a.Schedule.Shifts.Keys,Guests,Start,single.NextSeed,
                schedule:new[]{0},interactions:Types);
            f.SetOpening(m,5);
            f.SetSchedule(a.Schedule);
            single.Open(f,defer:a.CanDefer);
            while(!f.Finished) Check(f.Advance(f.Revision,true),"defer seating");
            Check(single.Close(f).Visits.Single().WaitReasons==WaitReason.None,"manual delay");
        }
        var analysis=new BusinessAnalysis(single.History,Array.Empty<ArrivalPlan>(),7);
        Check(analysis.Previous==null && analysis.PersonnelRateChange==null &&
            analysis.Current.Employees[Staff[0]].ConsecutiveDays==5,"streak");

        var rotation=new DailyLedger(Staff,Staff.Take(2));
        for(int d=0;d<15;d++)
        {
            var m=new OpeningConditions(new ServiceRecords(rotation.History,d));
            var a=StaffingAdvice.Create(rotation,d==0?StaffingPolicy.Sales:StaffingPolicy.Previous,
                2,ArrivalKind.Normal,Guests,m);
            var f=new ManualFloor(a.Schedule.Shifts.Keys,Guests,Start,rotation.NextSeed,2,
                schedule:new[]{0,0,6,6,12,12},interactions:Types);
            f.SetOpening(m,5);
            f.SetSchedule(a.Schedule);
            rotation.Open(f);
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"rotate");
            while(!f.Finished) Check(f.Advance(f.Revision),"rotate tick");
            rotation.Close(f);
        }
        var last=new BusinessAnalysis(rotation.History,Array.Empty<ArrivalPlan>(),7);
        Check(rotation.History.Any(d=>d.RecoveredBeforeOpening),"recovery");
        VerifyPeriod(last.Current);
    }

    public static string Run(string root)
    {
        checks=0;
        Boundaries();
        Waiting(true,2,2,WaitReason.NoInteraction);
        Waiting(false,2,3,WaitReason.NoSeat);
        Waiting(false,3,1,WaitReason.NoStaff);
        Preview(root);
        using var log=new StreamWriter(Path.Combine(root,"policies.csv"));
        log.WriteLine("Seed,Policy,Staff,Net,Personnel,Completed,Requests,Met,OffShift,WaitStaff,WaitSeat,Recovery");
        for(uint seed=1;seed<=10;seed++)
        foreach(bool hire in new[]{false,true})
        foreach(StaffingPolicy policy in Enum.GetValues(typeof(StaffingPolicy)))
            if(policy!=StaffingPolicy.Previous) Compare(log,seed,policy,hire);
        return $"PASS {checks} checks, 100 businesses, 6000 days, 45000 visits";
    }
}

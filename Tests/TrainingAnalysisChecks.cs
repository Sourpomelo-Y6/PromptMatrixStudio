using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class TrainingAnalysisChecks
{
    static readonly string[] Staff = {"a","b","c","d","e"};
    static readonly string[] Guests = {"one","two","three","four"};
    static readonly string[] Types = {"A","B"};
    static int checks, periods, relief, gains, off, rest;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static NormalPlaySessionV3 Start(string employee,string guest,string initial,uint seed) =>
        new NormalPlaySessionV3(Types,initial,true,seed,(t,a,r)=>true,
            (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","mock","mock"));

    // One sustained stamina specialization alongside rotating daily policies.
    static TrainingPolicy Focus(string id,int day) => id=="c" ? TrainingPolicy.Stamina :
        (TrainingPolicy)((day+Array.IndexOf(Staff,id))%4);

    static void Series(string root)
    {
        var book=new DailyLedger(Staff,Staff.Take(4),equipmentEnabled:true,trainingEnabled:true);
        var plans=new List<ArrivalPlan>();
        var block=new ArrivalBlock(42);
        using var output=new StreamWriter(Path.Combine(root,"periods.csv"));
        output.WriteLine("window,end,group,days,off,assigned,completed,xp,service,speed,stamina,rest,relief");
        for(int day=1;day<=60;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var morning=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(morning,Guests,book.History);
            plans.Add(p);
            var buy=day switch {2=>Equipment.WaitingArea,10=>Equipment.Comfort,
                15=>Equipment.FifthSeat,20=>Equipment.RestRoom,_=>Equipment.None};
            var a=StaffingAdvice.Create(book,StaffingPolicy.Forecast,4,p.Kind,Guests,morning,buy,
                day==3?new[]{"e"}:null);
            // Force a stretch of long shifts so raw scores and actual satisfaction diverge.
            var roster=day<=7 ? a.Edit(a.Schedule.Shifts.ToDictionary(x=>x.Key,
                x=>x.Value.Fatigue==EmployeeShift.Limit ? ShiftKind.Off : ShiftKind.FullDay)) : a.Schedule;
            var f=p.Open(roster.Shifts.Keys,Start,book.NextSeed,4,a.Costs.Capacity,Types,
                (s,g)=>true,(ServicePolicy)(day%3));
            f.SetOpening(morning,8);
            f.SetSchedule(roster);
            book.Open(f,buy,policies:roster.Shifts.Keys.ToDictionary(id=>id,
                id=>Focus(id,day)));
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"automatic");
            while(!f.Finished) Check(f.Advance(f.Revision),"advance");
            book.Close(f);
            foreach(int window in new[]{7,30})
            foreach(ArrivalKind? filter in new ArrivalKind?[]{null,ArrivalKind.Busy,ArrivalKind.Early,
                ArrivalKind.Late,ArrivalKind.Normal,ArrivalKind.Quiet})
            {
                var report=new BusinessAnalysis(book.History,plans,window,filter);
                Check((report.Previous!=null)==(day>=window*2),"previous");
                void Verify(PeriodSummary period,int end)
                {
                    periods++;
                    var days=book.History.Where(d=>d.Day>end-window && d.Day<=end &&
                        (!filter.HasValue || plans[d.Day-1].Kind==filter)).ToArray();
                    var training=period.Training;
                    Check(training.Total.Records.Count==days.Sum(d=>d.HiredOn.Count),"total");
                    Check(training.Employees.Count==days.SelectMany(d=>d.HiredOn.Keys).Distinct().Count(),"employees");
                    Check(training.Policies.Count==4,"all policies");
                    foreach(var row in training.Total.Records)
                    {
                        int i=row.Day-1;
                        var d=book.History[i];
                        var id=row.Employee;
                        var assigned=d.Visits.Where(v=>v.Employee==id).ToArray();
                        int done=assigned.Count(v=>v.Status==VisitStatus.Completed);
                        var shift=d.Schedule.Shifts[id];
                        int basis=shift.Kind==ShiftKind.Off?0:shift.Kind==ShiftKind.FullDay?8:5;
                        Check(row.Assigned==assigned.Length && row.Completed==done &&
                            row.Experience==Math.Min(20,basis+assigned.Length+done*2),"receipts");
                        Check(row.After==d.NextTraining[id] && row.Policy==Focus(id,row.Day),"policy");
                        var prior=d.HiredOn[id]==row.Day?null:book.History[i-1].NextTraining[id];
                        Check(row.ServiceGain==row.After.Service.Level-(prior?.Service.Level??20) &&
                            row.SpeedGain==row.After.Speed.Level-(prior?.Speed.Level??20) &&
                            row.StaminaGain==row.After.Stamina.Level-(prior?.Stamina.Level??20),"daily increase");
                        int normal=shift.NextFatigue(done,assigned.Sum(v=>v.ExtensionSteps),d.Costs.Has(Equipment.RestRoom));
                        Check(row.Shift==shift && row.NextFatigue==d.NextFatigue[id] &&
                            row.FatigueRelief==normal-d.NextFatigue[id],"fatigue");
                    }
                    void Group(TrainingSummary x,string label,Func<TrainingRecord,bool> match)
                    {
                        var rows=training.Total.Records.Where(match).ToArray();
                        Check(x.Records.SequenceEqual(rows),"membership");
                        int work=rows.Count(r=>r.Shift.Kind!=ShiftKind.Off);
                        Check(x.WorkDays==work && x.DaysOff==rows.Length-work &&
                            x.Assigned==rows.Sum(r=>r.Assigned) && x.Completed==rows.Sum(r=>r.Completed),"shifts");
                        Check(x.Experience==rows.Sum(r=>r.Experience) && x.ServiceGain==rows.Sum(r=>r.ServiceGain) &&
                            x.SpeedGain==rows.Sum(r=>r.SpeedGain) && x.StaminaGain==rows.Sum(r=>r.StaminaGain),"growth");
                        Check(x.NeedsRest==rows.Count(r=>r.NextFatigue==100) &&
                            x.AverageNextFatigue==rows.Average(r=>(double?)r.NextFatigue) &&
                            x.FatigueRelief==rows.Sum(r=>r.FatigueRelief),"averages");
                        Check(x.ExperiencePerWorkDay==(work==0?(double?)null:(double)x.Experience/work) &&
                            x.CompletedPerWorkDay==(work==0?(double?)null:(double)x.Completed/work),"rates");
                        if(day==60 && !filter.HasValue)
                            output.WriteLine($"{window},{end},{label},{work},{x.DaysOff},{x.Assigned},{x.Completed},{x.Experience},{x.ServiceGain},{x.SpeedGain},{x.StaminaGain},{x.NeedsRest},{x.FatigueRelief}");
                    }
                    Group(training.Total,"all",r=>true);
                    foreach(var pair in training.Employees)
                    {
                        Group(pair.Value,pair.Key,r=>r.Employee==pair.Key);
                        Check(pair.Value.WorkDays==period.Employees[pair.Key].WorkDays &&
                            pair.Value.Completed==period.Employees[pair.Key].Completed,"personnel report");
                    }
                    foreach(var pair in training.Policies) Group(pair.Value,pair.Key.ToString(),r=>r.Policy==pair.Key);
                    if(day==60 && window==30 && !filter.HasValue)
                    {
                        var t=training.Total;
                        relief+=t.FatigueRelief; gains+=t.ServiceGain+t.SpeedGain+t.StaminaGain;
                        off+=t.DaysOff; rest+=t.NeedsRest;
                    }
                }
                Verify(report.Current,day);
                if(report.Previous!=null) Verify(report.Previous,day-window);
            }
        }
        Check(gains>0 && off>0 && rest>0 && relief>0,$"coverage {gains} {off} {rest} {relief}");
    }
    static void Restart(string root)
    {
        var id=Guid.NewGuid();
        BusinessSave Load(bool create=false)=>new BusinessSave(root,StudioStorage.ResolveDataFile,
            new string('c',64),id,(seed,seats,cap)=>new ManualFloor(Staff,Guests,Start,seed,seats,
                capacity:cap,interactions:Types),create,Guests,create?(uint?)42:null,
                create?Staff.Take(4):null,create,create,create);
        var b=Load(true);
        var empty=new BusinessAnalysis(b,7).Current;
        for(int day=1;day<=4;day++)
        {
            b.SaveTraining(b.Generation,"a",TrainingPolicy.Speed);
            b.Open(b.Generation,4,schedule:b.Suggest(StaffingPolicy.Forecast,4).Schedule);
            var f=b.Floor;
            if(day==1)
            {
                Check(f.Advance(f.Revision),"arrival");
                var v=f.Queue.First();
                var a=f.Recommend(v.Id);
                Check(f.Seat(f.Revision,v.Id,1,a.Employee,a.Initial) && f.ConfirmEnd(f.Revision,v.Id) &&
                    f.Settle(f.Revision,v.Id)!=null,"cancel");
            }
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"automatic");
            while(!f.Finished) Check(f.Advance(f.Revision),"advance");
            var live=new BusinessAnalysis(b,7).Current;
            b.Close(b.Generation);
            Check(live.Training.Total.Records.Count==(day-1)*4,"snapshot cutoff");
            b.PrepareNext(b.Generation);
        }
        Check(empty.Training.Total.Records.Count==0,"empty cutoff");
        var original=new BusinessAnalysis(b,7).Current.Training;
        b.SaveTraining(b.Generation,"a",TrainingPolicy.Service);
        var copy=new BusinessAnalysis(Load(),7).Current.Training;
        Check(copy.Total.Assigned==copy.Total.Completed+1,"cancel counted");
        Check(copy.Policies[TrainingPolicy.Service].Records.Count==0,"draft excluded");
        Check(copy.Total.Records.Select(r=>(r.Day,r.Employee,r.Policy,r.Experience,r.ServiceGain,r.SpeedGain,
            r.StaminaGain,r.NextFatigue)).SequenceEqual(original.Total.Records.Select(r=>(r.Day,r.Employee,r.Policy,
            r.Experience,r.ServiceGain,r.SpeedGain,r.StaminaGain,r.NextFatigue))),"restore");
        var legacy=Guid.NewGuid();
        var old=new BusinessSave(root,StudioStorage.ResolveDataFile,new string('b',64),legacy,
            (seed,seats,cap)=>new ManualFloor(Staff,Guests,Start,seed,seats,capacity:cap,interactions:Types),
            true,Guests,42,Staff.Take(4),true,true);
        old.Open(old.Generation,4,schedule:old.Suggest(StaffingPolicy.Forecast,4).Schedule);
        Check(old.Floor.ChangeMode(old.Floor.Revision,ServiceMode.Automatic),"legacy mode");
        while(!old.Floor.Finished) Check(old.Floor.Advance(old.Floor.Revision),"legacy step");
        old.Close(old.Generation);
        var report=new BusinessAnalysis(old,7).Current;
        Check(report.Employees.Count==4 && report.Training.Employees.Count==0 &&
            report.Training.Total.ExperiencePerWorkDay==null,"legacy");
    }

    public static string Run(string root)
    {
        Series(root);
        Restart(root);
        return $"PASS {checks} checks, {periods} periods, {gains} gains, {off} off, {rest} rest, {relief} relief";
    }
}

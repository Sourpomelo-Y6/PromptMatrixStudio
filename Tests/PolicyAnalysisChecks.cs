using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class PolicyAnalysisChecks
{
    static readonly string[] Staff = {"a","b","c","d","e"};
    static readonly string[] Guests = {"one","two","three","four"};
    static readonly string[] Types = {"A","B"};
    static int checks, periods, switches, afterHours, penalties;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static NormalPlaySessionV3 Start(string employee,string guest,string initial,uint seed) =>
        new NormalPlaySessionV3(Types,initial,true,seed,(t,a,r)=>true,
            (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","mock","mock"));

    // Compare against the live sessions before they are discarded on restart.
    static int Live(ManualFloor floor, DailyResult day)
    {
        int steps=0;
        foreach (var v in floor.Visits.Where(v=>v.Status==VisitStatus.Completed))
        {
            var receipt=day.Visits.Single(x=>x.Id==v.Id);
            Check(receipt.ServiceSteps==v.History.Count && receipt.RawSatisfaction==v.Score.Total,"live receipt");
            steps+=v.History.Count;
            switches+=v.History.Count(x=>x.Kind==EntryKindV3.Switch);
            afterHours+=v.History.Count-v.OpenSeatSteps;
            if(receipt.Satisfaction!=receipt.RawSatisfaction) penalties++;
        }
        return steps;
    }

    static double? Ratio(long n,int d) => d==0 ? (double?)null : (double)n/d;

    static void Review(IReadOnlyList<DailyResult> history,IReadOnlyList<ArrivalPlan> plans,
        List<int> steps, Dictionary<string,int> qualified, StreamWriter output)
    {
        int last=history.Count;
        foreach(int window in new[]{7,30})
        foreach(ArrivalKind? filter in new ArrivalKind?[]{null,ArrivalKind.Busy,ArrivalKind.Early,
            ArrivalKind.Late,ArrivalKind.Normal,ArrivalKind.Quiet})
        {
            var report=new BusinessAnalysis(history,plans,window,filter,4);
            Check((report.Previous!=null)==(last>=2*window),"comparison cutoff");
            void Verify(PeriodSummary period,int end)
            {
                periods++;
                Check(period.Policies.Count==3 && period.Policies.Values.Sum(x=>x.Net)==period.Net &&
                    period.Policies.Values.Sum(x=>x.Visits)==period.Visits.Count,"totals");
                foreach(ServicePolicy policy in Enum.GetValues(typeof(ServicePolicy)))
                {
                    var row=period.Policies[policy];
                    var days=history.Where(d=>d.Day>end-window && d.Day<=end && d.Policy==policy &&
                        (filter==null || plans[d.Day-1].Kind==filter)).ToArray();
                    Check(row.Policy==policy && days.SequenceEqual(row.Days),"selection");
                    var all=days.SelectMany(d=>d.Visits).ToArray();
                    var done=all.Where(v=>v.Status==VisitStatus.Completed).ToArray();
                    int count=done.Length;
                    int turns=days.Sum(d=>steps[d.Day-1]);
                    long sales=done.Sum(v=>(long)v.Paid.Value);
                    long net=days.Sum(d=>d.Closing-d.Opening);
                    Check(row.Visits==all.Length && row.Completed==count && row.CompletionRate==Ratio(count,all.Length) &&
                        row.VisitsPerDay==Ratio(all.Length,days.Length),"volume");
                    Check(row.Sales==sales && row.Expenses==sales-net && row.Net==net &&
                        row.NetPerDay==Ratio(net,days.Length),"ledger");
                    Check(row.AveragePayment==Ratio(sales,count) && row.Steps==turns &&
                        row.SalesPerStep==Ratio(sales,turns) && row.AverageSteps==Ratio(turns,count),"efficiency");
                    Check(row.AverageScore==done.Average(v=>v.Satisfaction) &&
                        row.AverageRawScore==done.Average(v=>v.RawSatisfaction),"score");
                    Check(row.Timeout==all.Count(v=>v.Status==VisitStatus.Timeout) &&
                        row.Full==all.Count(v=>v.Status==VisitStatus.Full) &&
                        row.Closing==all.Count(v=>v.Status==VisitStatus.Closing) &&
                        row.Cancelled==all.Count(v=>v.Status==VisitStatus.Cancelled),"departures");
                    int[] staff=days.Select(d=>d.Schedule.Shifts.Count(s=>s.Value.Kind!=ShiftKind.Off)).ToArray();
                    Check(row.AverageStaff==Ratio(staff.Sum(),staff.Length) && row.DaysByStaff.Values.Sum()==days.Length &&
                        staff.All(n=>row.DaysByStaff[n]==staff.Count(x=>x==n)),"staff");
                    Check(row.DaysByKind.Values.Sum()==days.Length && row.DaysByKind.All(k=>
                        days.Count(d=>plans[d.Day-1].Kind==k.Key)==k.Value),"arrival kinds");
                    int repeat=days.Sum(d=>d.Visits.Count(v=>history.Take(d.Day-1).Any(h=>h.Visits.Any(x=>x.Guest==v.Guest))));
                    Check(row.RepeatVisits==repeat,"prior day");
                    int regular=days.Sum(d=>plans[d.Day-1].PreferredEmployees.Count(x=>x!=null));
                    int added=qualified.Values.Count(i=>days.Any(d=>d.Day==i));
                    Check(days.Length==0 ? row.RegularVisits==null && row.NewRegulars==null :
                        row.RegularVisits==regular && row.NewRegulars==added,"regular qualification");
                    if(last==60 && end==last && filter==null)
                    {
                        string Number(double? n) => n?.ToString("F3",CultureInfo.InvariantCulture) ?? "";
                        string Mix<T>(IReadOnlyDictionary<T,int> counts) =>
                            string.Join("|",counts.OrderBy(p=>p.Key).Select(p=>$"{p.Key}={p.Value}"));
                        output.WriteLine($"{window},{policy},{days.Length},{all.Length},{count},{turns},{sales},{net},{repeat},{regular},{added},{row.Timeout},{row.Full},{row.Closing},"+
                            $"{row.Cancelled},{row.Expenses},{Number(row.NetPerDay)},{Number(row.CompletionRate)},{Number(row.AveragePayment)},"+
                            $"{Number(row.AverageSteps)},{Number(row.SalesPerStep)},{Number(row.AverageScore)},{Number(row.AverageRawScore)},"+
                            $"{Number(row.AverageStaff)},{Mix(row.DaysByKind)},{Mix(row.DaysByStaff)}");
                    }
                }
            }
            Verify(report.Current,last);
            if(report.Previous!=null) Verify(report.Previous,last-window);
        }
    }

    static void Series(string root)
    {
        var book=new DailyLedger(Staff,Staff.Take(4),equipmentEnabled:true);
        var plans=new List<ArrivalPlan>();
        var block=new ArrivalBlock(42);
        var steps=new List<int>();
        var qualified=new Dictionary<string,int>();
        using var output=new StreamWriter(Path.Combine(root,"periods.csv"));
        output.WriteLine("window,policy,days,visits,done,steps,sales,net,repeat,regular,newRegulars,timeout,full,closing,cancelled,expenses,netPerDay,completionRate,unitPrice,averageSteps,salesPerStep,satisfaction,rawScore,averageStaff,arrivalMix,staffMix");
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
            f.SetOpening(morning,7);
            f.SetSchedule(roster);
            book.Open(f,buy);
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"automatic");
            while(!f.Finished) Check(f.Advance(f.Revision),"advance");
            steps.Add(Live(f,book.Close(f)));
            var tomorrow=new OpeningConditions(new ServiceRecords(book.History,day));
            foreach(string g in Guests)
                if(tomorrow.RegularSince(g) is int since) qualified[g]=since;
            Review(book.History,plans,steps,qualified,output);
        }
        Check(qualified.Count>0 && switches>0 && afterHours>0 && penalties>0,$"coverage {qualified.Count} {switches} {afterHours} {penalties}");
    }

    static void Restart(string root)
    {
        var id=Guid.NewGuid();
        BusinessSave Load(bool create=false)=>new BusinessSave(root,StudioStorage.ResolveDataFile,
            new string('c',64),id,(seed,seats,cap)=>new ManualFloor(Staff,Guests,Start,seed,seats,
                capacity:cap,interactions:Types),create,Guests,create?(uint?)42:null,
                create?Staff.Take(4):null,create,create);
        var b=Load(true);
        var empty=new BusinessAnalysis(b,7).Current;
        for(int day=1;day<=4;day++)
        {
            var policy=(ServicePolicy)(day%3);
            b.SaveDraft(b.Generation,4,b.Suggest(StaffingPolicy.Forecast,4).Schedule,policy:policy);
            b.OpenDraft(b.Generation);
            var f=b.Floor;
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"mode");
            while(!f.Finished) Check(f.Advance(f.Revision),"play");
            Check(new BusinessAnalysis(b,7).Current.Policies.Values.Sum(x=>x.Days.Count)==day-1,"not posted");
            Live(f,b.Close(b.Generation));
            b.PrepareNext(b.Generation);
        }
        Check(empty.Policies.Values.All(x=>x.Days.Count==0 && x.NetPerDay==null),"empty snapshot");
        var before=new BusinessAnalysis(b,7).Current;
        b.SavePolicy(b.Generation,ServicePolicy.UnitPrice);
        var after=new BusinessAnalysis(Load(),7).Current;
        foreach(var pair in before.Policies)
        {
            var x=pair.Value;
            var y=after.Policies[pair.Key];
            Check(x.Days.Select(d=>d.Day).SequenceEqual(y.Days.Select(d=>d.Day)) &&
                x.SalesPerStep==y.SalesPerStep && x.AverageScore==y.AverageScore &&
                x.Steps==y.Steps && x.Net==y.Net && x.RegularVisits==y.RegularVisits &&
                x.NewRegulars==y.NewRegulars && x.RepeatVisits==y.RepeatVisits,"restored");
        }
    }

    static void NoService()
    {
        var b=new DailyLedger();
        var f=new ManualFloor(Staff,Guests,Start,b.NextSeed,interactions:Types);
        b.Open(f);
        while(!f.Finished) Check(f.Advance(f.Revision,true),"defer");
        b.Close(f);
        var row=new BusinessAnalysis(b.History,Array.Empty<ArrivalPlan>(),7).Current.Policies[ServicePolicy.Standard];
        Check(row.Visits>0 && row.CompletionRate==0 && row.AveragePayment==null && row.AverageScore==null &&
            row.SalesPerStep==null && row.AverageSteps==null && row.AverageStaff==null &&
            row.DaysByKind.Count==0 && row.NewRegulars==null && row.RepeatVisits==0,"legacy no service");
    }

    static void CancelledAndEmpty()
    {
        var b=new DailyLedger();
        foreach (var times in new[]{Array.Empty<int>(),new[]{0}})
        {
            var f=new ManualFloor(Staff,Guests,Start,b.NextSeed,schedule:times,interactions:Types);
            b.Open(f);
            Check(f.Advance(f.Revision),"first step");
            if(times.Length>0)
            {
                var id=f.Queue.Single().Id;
                Check(f.Seat(f.Revision,id,1,Staff[0],Types[0]) && f.ConfirmEnd(f.Revision,id) &&
                    f.Settle(f.Revision,id)!=null,"cancel before action");
            }
            while(!f.Finished) Check(f.Advance(f.Revision),"end");
            b.Close(f);
            var row=new BusinessAnalysis(b.History,Array.Empty<ArrivalPlan>(),7).Current.Policies[ServicePolicy.Standard];
            Check(row.Cancelled==times.Length && row.Completed==0 && row.Steps==0 &&
                row.NetPerDay==-DailyLedger.BasicCost && row.SalesPerStep==null,"zero service");
            Check(times.Length==0 ? row.CompletionRate==null : row.CompletionRate==0,"zero denominator");
        }
    }

    public static string Run(string root)
    {
        NoService();
        CancelledAndEmpty();
        Series(root);
        Restart(root);
        return $"PASS {checks} checks, {periods} periods, {switches} switches, {afterHours} after-hours steps, {penalties} adjusted scores";
    }
}

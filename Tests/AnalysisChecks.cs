using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class AnalysisChecks
{
    private static int checks;
    private static readonly string[] staff = { "A","B","C","D" };
    private static readonly string[] guests = { "X","Y","Z" };
    private static readonly string[] types = { "talk" };
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static NormalPlaySessionV3 Start(string s,string g,string i,uint n) =>
        new NormalPlaySessionV3(types,i,true,2u,(a,b,c)=>true,
            (a,b,c,d)=>new NormalPlayAsset("mock","mock.png","台詞","描写"));

    private static void Finish(ManualFloor f)
    {
        for(int i=0;i<60 && !f.Finished;i++)
            if(!f.Advance(f.Revision,true)) throw new Exception(f.Error);
        Check(f.Finished,"finished");
    }

    private static void EmptyAndCancelled()
    {
        var book=new DailyLedger();
        BusinessAnalysis Report() => new BusinessAnalysis(book.History,Array.Empty<ArrivalPlan>(),7);
        Check(Report().Current.FirstDay==null && Report().Current.DepartureRate==null &&
            Report().Previous==null && Report().NetChange==null,"empty");
        foreach(var times in new[]{Array.Empty<int>(),new[]{0,0,0,19},new[]{0}})
        {
            var f=new ManualFloor(staff,guests,Start,book.NextSeed,schedule:times,interactions:types);
            book.Open(f);
            if(times.Length==1)
            {
                Check(f.Advance(f.Revision),"arrive");
                var id=f.Queue.Single().Id;
                Check(f.Seat(f.Revision,id,1,"A","talk") && f.ConfirmEnd(f.Revision,id) &&
                    f.Settle(f.Revision,id)!=null,"cancel");
            }
            Finish(f);
            book.Close(f);
            var report=Report().Current;
            Check(report.Net==-300*book.History.Count && report.AveragePayment==null &&
                report.MatchRate==null && report.Employees.Count==0,"no payments");
            if(times.Length==0) Check(report.Visits.Count==0 && report.Days.Count==1,"no arrivals");
            if(times.Length==4) Check(report.Full==1 && report.Timeout==2 && report.Closing==1 &&
                report.DepartureRate==1 && report.Guests["X"].Visits.Count==2,"all departed");
        }
        var current=Report().Current;
        Check(current.Cancelled==1 && current.Guests["X"].LastDay==3 && current.Guests["X"].Paid==0 &&
            current.Visits.All(v=>v.Kind==null && v.Arrival==null),"legacy");
        try { new BusinessAnalysis(book.History,Array.Empty<ArrivalPlan>(),7,ArrivalKind.Normal);
            throw new Exception("legacy filter"); }
        catch(ArgumentException) { checks++; }
    }

    private static void Verify(PeriodSummary p, DailyLedger book,List<ArrivalPlan> plans,
        int first,int last,ArrivalKind? kind)
    {
        var days=book.History.Where(d=>d.Day>=first && d.Day<=last &&
            (kind==null || plans[d.Day-1].Kind==kind)).ToArray();
        var rows=days.SelectMany(d=>d.Visits).ToArray();
        var done=rows.Where(v=>v.Status==VisitStatus.Completed).ToArray();
        var requested=done.Where(v=>v.PreferredEmployee!=null).ToArray();
        long sales=rows.Sum(v=>(long)(v.Paid??0));
        Check(p.FirstDay==first && p.LastDay==last && p.Days.SequenceEqual(days),"window");
        Check(p.Visits.Select(v=>v.Receipt.Id).SequenceEqual(rows.Select(v=>v.Id)),"order");
        Check(p.Sales==sales && p.Net==days.Sum(d=>d.Closing-d.Opening) &&
            p.Purchases==days.Count(d=>d.Day==31)*500 && p.Maintenance==days.Count(d=>d.Day>=31)*50,"money");
        Check(p.Completed==done.Length && p.Cancelled+p.Full+p.Timeout+p.Closing+p.Completed==rows.Length &&
            p.Full==days.Sum(d=>d.Count(VisitStatus.Full)) && p.Timeout==days.Sum(d=>d.Count(VisitStatus.Timeout)) &&
            p.Closing==days.Sum(d=>d.Count(VisitStatus.Closing)),"outcomes");
        Check(p.AveragePayment==done.Select(v=>v.Paid).Average() &&
            p.DepartureRate==rows.Select(v=>v.Employee==null ? (int?)1 : 0).Average(),"averages");
        Check(p.Requests==requested.Length && p.Met==requested.Count(v=>v.PreferredEmployee==v.Employee) &&
            p.MatchRate==requested.Select(v=>v.Employee==v.PreferredEmployee ? (int?)1 : 0).Average(),"preference");
        Check(p.Employees.Values.Sum(e=>e.Sales)==sales && p.Guests.Values.Sum(g=>g.Paid)==sales &&
            p.Employees.Values.Sum(e=>e.UnseatedRequests)==p.UnseatedRequests,"reconcile");
        foreach(var pair in p.Employees)
        {
            var e=pair.Value;
            var actual=done.Where(v=>v.Employee==pair.Key).ToArray();
            var wanted=requested.Where(v=>v.PreferredEmployee==pair.Key).ToArray();
            Check(e.Completed==actual.Length && e.Sales==actual.Sum(v=>v.Paid??0) &&
                e.Rated==actual.Length && e.AverageScore==actual.Average(v=>v.Satisfaction),"employee");
            Check(e.Requests==wanted.Length && e.Met==wanted.Count(v=>v.Employee==pair.Key) &&
                e.MatchRate==wanted.Select(v=>v.Employee==pair.Key ? (int?)1 : 0).Average(),"request");
        }
        foreach(string g in rows.Select(v=>v.Guest).Distinct())
        {
            var summary=p.Guests[g];
            Check(summary.LastDay==days.Last(d=>d.Visits.Any(v=>v.Guest==g)).Day &&
                summary.Visits.Count==rows.Count(v=>v.Guest==g) && summary.Paid==rows.Where(v=>v.Guest==g).Sum(v=>v.Paid??0)
                && summary.SatisfiedDays==days.Count(d=>d.Visits.Any(v=>v.Guest==g && v.Satisfaction>=70)),"guest");
        }
    }

    private static void Series(string root)
    {
        using var csv=new StreamWriter(Path.Combine(root,"periods.csv"));
        csv.WriteLine("Window,Kind,First,Last,Days,Visits,Completed,Sales,Expenses,Net,PreviousNet,Change,Requested,Met,UnseatedRequests");
        var book=new DailyLedger();
        var block=new ArrivalBlock(42);
        var plans=new List<ArrivalPlan>();
        for(int day=1;day<=60;day++)
        {
            if(day>block.FirstDay+9) block=block.Next();
            var m=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var plan=block.Plan(m,guests,book.History);
            plans.Add(plan);
            var f=plan.Open(staff,Start,book.NextSeed,4,day>=31?3:2,types,(s,g)=>true);
            f.SetOpening(m,4);
            book.Open(f,day==31);
            if(day!=30 && day!=60) Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"auto");
            Finish(f);
            var result=book.Close(f);
            var today=new BusinessAnalysis(book.History,plans,7).Current.Visits.Where(v=>v.Day==day).ToArray();
            Check(today.Select(v=>v.MorningPreference).SequenceEqual(result.Visits.Select(v=>m.Preferred(v.Guest))) &&
                today.Select(v=>v.Arrival.Value).SequenceEqual(f.Visits.Select(v=>v.Arrival)),"historical detail");
            foreach(int n in new[]{7,30})
            foreach(var kind in new ArrivalKind?[]{null,ArrivalKind.Normal,ArrivalKind.Quiet,ArrivalKind.Early,ArrivalKind.Late,ArrivalKind.Busy})
            {
                var report=new BusinessAnalysis(book.History,plans,n,kind);
                var p=report.Current;
                Verify(p,book,plans,Math.Max(1,day-n+1),day,kind);
                if(day<2*n) Check(report.Previous==null && report.NetChange==null &&
                    report.SalesChange==null && report.VisitChange==null,"short history");
                else
                {
                    Verify(report.Previous,book,plans,day-2*n+1,day-n,kind);
                    Check(report.NetChange==p.Net-report.Previous.Net && report.SalesChange==p.Sales-report.Previous.Sales &&
                        report.VisitChange==p.Visits.Count-report.Previous.Visits.Count,"delta");
                }
                if(day==60)
                {
                    csv.WriteLine($"{n},{kind},{p.FirstDay},{p.LastDay},{p.Days.Count},{p.Visits.Count},{p.Completed},{p.Sales},{p.Expenses},{p.Net},{report.Previous.Net},{report.NetChange},{p.Requests},{p.Met},{p.UnseatedRequests}");
                    if(kind==null) Check(p.UnseatedRequests>0 && p.Requests>p.Met && p.Met>0,"actual substitutions");
                }
            }
        }
    }

    private static void Saved(string root)
    {
        var id=Guid.NewGuid();
        BusinessSave Read(bool create) => new BusinessSave(root,StudioStorage.ResolveDataFile,new string('a',64),id,
            (seed,seats,cap)=>new ManualFloor(staff,guests,Start,seed,seats,capacity:cap,interactions:types),
            create,guests,create ? (uint?)42 : null);
        var b=Read(true);
        b.Open(b.Generation,4,true);
        Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"auto");
        Finish(b.Floor);
        var empty=new BusinessAnalysis(b,7);
        Check(empty.Current.Days.Count==0 && empty.Current.Expenses==0,"not posted");
        b.Close(b.Generation);
        b.PrepareNext(b.Generation);
        b.Open(b.Generation,4);
        var copy=Read(false);
        var bytes=File.ReadAllBytes(copy.PathName);
        var p=new BusinessAnalysis(copy,7,ArrivalKind.Normal).Current;
        Check(p.LastDay==1 && p.Purchases==500 && p.Maintenance==50 && p.Net==copy.Balance-1000 &&
            p.Visits.Count==8 && empty.Current.Days.Count==0,"snapshot");
        Check(bytes.SequenceEqual(File.ReadAllBytes(copy.PathName)),"read only");
    }

    public static string Run(string root)
    {
        EmptyAndCancelled();
        Series(root);
        Saved(root);
        return $"PASS {checks} checks, 60 days, 720 comparisons, saved and legacy";
    }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class CustomerAnalysisChecks
{
    static readonly string[] Staff={"a","b","c","d","e"};
    static readonly string[] Guests={"one","two","three","four"};
    static readonly string[] Types={"A","B"};
    static readonly string[] Traits={"ab","bc","cd","de","ea"};
    static readonly string[] Likes={"abc","bcd","cde","dea"};
    static readonly Dictionary<(int,string),string> Picks=new Dictionary<(int,string),string>();
    static int checks,periods;
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception(label);
        checks++;
    }

    static string[] Ids(string s)=>s.Select(c=>c.ToString()).ToArray();
    static ICustomerDay Profiles()=>new CustomerDay(
        Staff.ToDictionary(s=>s,s=>Ids(Traits[Array.IndexOf(Staff,s)])),
        Guests.ToDictionary(g=>g,g=>Ids(Likes[Array.IndexOf(Guests,g)])));
    static int Stars(string g,string s)
    {
        string t=Traits[Array.IndexOf(Staff,s)], p=Likes[Array.IndexOf(Guests,g)];
        return (t.Contains(p[0])?2:0)+t.Count(c=>p.Substring(1).Contains(c));
    }

    static void Outcome(CustomerOutcome result,IEnumerable<DailyVisit> source)
    {
        var rows=source.ToArray();
        Check(result.Completed==rows.Length && result.Sales==rows.Sum(v=>v.Paid.Value) &&
            result.Satisfaction==rows.Sum(v=>v.Satisfaction.Value) &&
            result.AverageSatisfaction==rows.Average(v=>(double?)v.Satisfaction) &&
            result.AveragePayment==rows.Average(v=>(double?)v.Paid) &&
            result.Satisfied==rows.Count(v=>v.Satisfaction>=70),"outcome");
    }

    static void Group(CustomerSummary result,IEnumerable<DailyVisit> source)
    {
        var rows=source.ToArray();
        var done=rows.Where(v=>v.Status==VisitStatus.Completed).ToArray();
        var requests=done.Where(v=>v.PreferredEmployee!=null).ToArray();
        var met=requests.Where(v=>v.Employee==v.PreferredEmployee).ToArray();
        Check(result.Visits==rows.Length && result.Unseated==rows.Count(v=>v.Employee==null) &&
            result.Cancelled==rows.Count(v=>v.Status==VisitStatus.Cancelled) &&
            result.Requests==requests.Length && result.MatchRate==(requests.Length==0?(double?)null:(double)met.Length/requests.Length) &&
            result.RequestRate==(done.Length==0?(double?)null:(double)requests.Length/done.Length),"group");
        Outcome(result.Total,done);
        Outcome(result.NoRequest,done.Where(v=>v.PreferredEmployee==null));
        Outcome(result.Met,met);
        Outcome(result.Substituted,requests.Except(met));
    }

    static void Verify(BusinessSave b,PeriodSummary p,int end,int window,ArrivalKind? filter)
    {
        periods++;
        var days=b.History.Where(d=>d.Day>end-window && d.Day<=end &&
            (!filter.HasValue || b.Plans[d.Day-1].Kind==filter)).ToArray();
        var rows=days.SelectMany(d=>d.Visits).ToArray();
        var a=p.Customers;
        Group(a.Total,rows);
        Check(a.Total.Total.Sales==p.Sales && a.Total.Total.Completed==p.Completed &&
            a.Total.Requests==p.Requests && a.Total.Met.Completed==p.Met &&
            a.Total.UnseatedRequests==p.UnseatedRequests && a.Total.CancelledRequests==
            rows.Count(v=>v.Status==VisitStatus.Cancelled && v.PreferredEmployee!=null),"period");
        var staff=b.History[end-1].HiredOn.Keys.ToArray();
        Check(a.Pairs.Count==staff.Length*Guests.Length && a.Stars.Count==4,"matrix");
        foreach(var g in Guests)
        {
            Group(a.Guests[g],rows.Where(v=>v.Guest==g));
            foreach(var s in staff)
            {
                var pair=a.Pairs[(g,s)];
                Check(pair.Stars==Stars(g,s) && pair.Preferred==(Picks[(end+1,g)]==s),"pair");
                Group(pair.Results,rows.Where(v=>v.Guest==g && v.Employee==s));
            }
        }
        foreach(var s in staff)
            Group(a.RequestedEmployees[s],days.SelectMany(d=>d.Visits.Where(v=>Picks[(d.Day,v.Guest)]==s)));
        for(int n=0;n<4;n++)
            Group(a.Stars[n],rows.Where(v=>v.Employee!=null && Stars(v.Guest,v.Employee)==n));
        foreach(var reason in Enum.GetValues(typeof(PreferenceFallback)).Cast<PreferenceFallback>().Skip(1))
            Outcome(a.Fallbacks[reason],rows.Where(v=>v.Status==VisitStatus.Completed && v.Fallback==reason));
        Check(a.Fallbacks.Values.Sum(x=>x.Completed)==a.Total.Substituted.Completed,"fallback sum");
        var changes=(from d in days from g in Guests
            let before=Picks[(d.Day,g)] let after=Picks[(d.Day+1,g)]
            where before!=after select (d.Day,g,before,after)).ToArray();
        Check(a.Changes.SequenceEqual(changes) && a.NewRequests==changes.Count(x=>x.before==null) &&
            a.Switches==changes.Count(x=>x.before!=null),"changes");
    }

    public static string Run(string root)
    {
        var id=Guid.NewGuid();
        BusinessSave Load(bool create=false,bool legacy=false)=>new BusinessSave(root,StudioStorage.ResolveDataFile,
            new string('c',64),legacy?Guid.NewGuid():id,(seed,seats,cap)=>new ManualFloor(Staff,Guests,
            (s,g,i,n)=>new NormalPlaySessionV3(Types,i,false,n,(t,a,r)=>true,
                (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","line","text")),
            seed,seats,capacity:cap,interactions:Types),create,Guests,create?(uint?)42:null,
            create?Staff.Take(4):null,create,create,create,customerFactory:legacy?null:new Func<ICustomerDay>(Profiles));
        var legacy=Load(true,true);
        Check(legacy.RuleVersion==8 && new BusinessAnalysis(legacy,7).Current.Customers==null,"legacy");
        var b=Load(true);
        var empty=new BusinessAnalysis(b,7).Current;
        string absent=null;
        int switches=0,first=0;
        using var log=new StreamWriter(Path.Combine(root,"days.csv"));
        log.WriteLine("day,visits,done,requests,met,missed,cancelled,new,switches");
        foreach(var g in Guests) Picks[(1,g)]=null;
        for(int day=1;day<=60;day++)
        {
            var advice=b.Suggest(StaffingPolicy.Forecast,4,Equipment.None,day==5?new[]{"e"}:null);
            var schedule=advice.Schedule;
            if(day==8) absent=Guests.Select(b.Opening.Preferred).First(s=>s!=null);
            if(day>=8 && day<=24)
                schedule=advice.Edit(new Dictionary<string,ShiftKind>{{absent,ShiftKind.Off}});
            b.Open(b.Generation,4,schedule:schedule);
            var floor=b.Floor;
            if(day==1 || day==27 || day==28)
            {
                Check(floor.Advance(floor.Revision),"arrival");
                var v=floor.Queue.First();
                var pick=floor.Recommend(v.Id);
                var employee=day==28 ? schedule.Shifts.First(x=>x.Key!=pick.Employee &&
                    x.Value.StatusAt(floor.Time)==ShiftStatus.Available).Key : pick.Employee;
                Check(floor.Seat(floor.Revision,v.Id,1,employee,pick.Initial),"seat");
                if(day!=28) Check(floor.ConfirmEnd(floor.Revision,v.Id) && floor.Settle(floor.Revision,v.Id)!=null,"cancel");
            }
            Check(floor.ChangeMode(floor.Revision,ServiceMode.Automatic),"auto");
            while(!floor.Finished) Check(floor.Advance(floor.Revision),"step");
            var live=new BusinessAnalysis(b,7).Current;
            var posted=b.Close(b.Generation);
            foreach(var g in Guests) Picks[(day+1,g)]=b.Customers.Preferred(g);
            if(day>1) Verify(b,live,day-1,7,null);
            foreach(int window in new[]{7,30})
            foreach(var filter in new ArrivalKind?[]{null,ArrivalKind.Normal,ArrivalKind.Quiet,ArrivalKind.Busy,
                ArrivalKind.Early,ArrivalKind.Late})
            {
                var report=new BusinessAnalysis(b,window,filter);
                Check((report.Previous!=null)==(day>=window*2),"previous");
                Verify(b,report.Current,day,window,filter);
                if(report.Previous!=null) Verify(b,report.Previous,day-window,window,filter);
            }
            var a=new BusinessAnalysis(b,7).Current.Customers;
            int acquired=a.Changes.Count(x=>x.Day==day && x.Before==null);
            int changed=a.Changes.Count(x=>x.Day==day && x.Before!=null);
            first+=acquired;
            switches+=changed;
            var done=posted.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
            log.WriteLine($"{day},{posted.Visits.Count},{done.Length},{done.Count(v=>v.PreferredEmployee!=null)},"+
                $"{done.Count(v=>v.PreferredEmployee==v.Employee)},{posted.Visits.Count(v=>v.Employee==null)},"+
                $"{posted.Visits.Count(v=>v.Status==VisitStatus.Cancelled)},{acquired},{changed}");
            b.PrepareNext(b.Generation);
        }
        Check(empty.Customers.Total.Visits==0 && empty.Customers.Total.MatchRate==null &&
              empty.Customers.Pairs.Count==0,"empty");
        var copy=Load();
        var restored=new BusinessAnalysis(copy,30);
        Verify(copy,restored.Current,60,30,null);
        Verify(copy,restored.Previous,30,30,null);
        Check(first==4 && switches>0,"acquisitions and switches");
        var visits=b.History.SelectMany(d=>d.Visits).ToArray();
        Check(visits.Any(v=>v.Employee==null) && visits.Any(v=>v.Fallback==PreferenceFallback.DayOff),"fallback");
        return $"PASS {checks} checks, {periods} periods, {visits.Length} visits, {first} acquired, {switches} changed";
    }
}

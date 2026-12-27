using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static partial class TrainingSaveChecks
{
    static int periods;
    static readonly Dictionary<string,int> first = new Dictionary<string,int>();
    static readonly Dictionary<string,int> since = new Dictionary<string,int>();
    static readonly HashSet<Guid> acquired = new HashSet<Guid>();
    static readonly HashSet<Guid> converted = new HashSet<Guid>();

    static double? Ratio(long value, int n) => n==0 ? (double?)null : (double)value/n;

    static void Traffic(CampaignTraffic t, DailyResult[] days, ArrivalSource? source, long cost)
    {
        bool Include(DailyVisit v)=>source.HasValue ? v.Source==source : v.Source!=ArrivalSource.Natural;
        var rows=days.SelectMany(d=>d.Visits).Where(Include).ToArray();
        var done=rows.Where(v=>v.Status==VisitStatus.Completed).ToArray();
        int Count(VisitStatus s)=>rows.Count(v=>v.Status==s);
        int requests=done.Count(v=>v.PreferredEmployee!=null);
        int met=done.Count(v=>v.PreferredEmployee==v.Employee);
        long sales=rows.Sum(v=>(long)(v.Paid??0));
        Check(t.Visits==rows.Length && t.Completed==done.Length && t.Cancelled==Count(VisitStatus.Cancelled) &&
            t.Full==Count(VisitStatus.Full) && t.Timeout==Count(VisitStatus.Timeout) &&
            t.Closing==Count(VisitStatus.Closing),"traffic");
        Check(t.Cost==cost && t.Sales==sales && t.SalesLessCost==sales-cost &&
            t.SalesPerCost==(cost==0?(double?)null:(double)sales/cost) &&
            t.CostPerVisit==Ratio(cost,rows.Length) && t.CostPerCompletion==Ratio(cost,done.Length),"cost");
        Check(t.Requests==requests && t.Met==met && t.MatchRate==Ratio(met,requests) &&
            t.CompletionRate==Ratio(done.Length,rows.Length) &&
            t.DepartureRate==Ratio(rows.Length-done.Length-t.Cancelled,rows.Length),"rates");
        Check(t.NewGuests==rows.Count(v=>acquired.Contains(v.Id)) &&
            t.NewRegulars==rows.Count(v=>converted.Contains(v.Id)) &&
            t.FirstDayVisits==days.Sum(d=>d.Visits.Count(v=>Include(v) && first[v.Guest]==d.Day)) &&
            t.RegularVisits==days.Sum(d=>d.Visits.Count(v=>Include(v) &&
                since.TryGetValue(v.Guest,out int date) && date<d.Day)) &&
            t.ReturningVisits+t.FirstDayVisits+t.RegularVisits==t.Visits,"guest classes");
    }

    static void Summary(CampaignSummary s, IEnumerable<DailyResult> input)
    {
        var days=input.ToArray();
        long ads=days.Sum(d=>(long)d.Costs.Campaign.AdCost);
        long events=days.Sum(d=>(long)d.Costs.Campaign.EventCost);
        Check(s.Days==days.Length && s.Sales==days.Sum(d=>d.Sales) && s.Net==days.Sum(d=>d.Net) &&
            s.NetPerDay==Ratio(s.Net,days.Length) && s.Expenses==days.Sum(d=>d.Expenses),"whole days");
        Check(s.AdDays==days.Count(d=>d.Costs.Campaign.Ad!=CampaignAd.None) &&
            s.EventDays==events/300 && s.SpreadDays==days.Count(d=>d.Costs.Campaign.Spread) &&
            s.CombinedDays==days.Count(d=>d.Costs.Campaign.EventCost>0 && d.Costs.Campaign.AdCost>0),"day counts");
        Check(s.Trimmed==days.Where(d=>d.Costs.Campaign.EventCost>0)
            .Sum(d=>((d.Day-1)/30%4==1?4:3)-d.Visits.Count(v=>v.Source==ArrivalSource.Event)),"trim");
        Traffic(s.Natural,days,ArrivalSource.Natural,0);
        Traffic(s.Advertising,days,ArrivalSource.Advertisement,ads);
        Traffic(s.Events,days,ArrivalSource.Event,events);
        Traffic(s.Added,days,null,ads+events);
        Check(s.Natural.Sales+s.Added.Sales==s.Sales &&
            s.Advertising.Sales+s.Events.Sales==s.Added.Sales,"source totals");
    }

    static void Period(BusinessSave b, PeriodSummary p, int end, int window, ArrivalKind? filter)
    {
        periods++;
        var days=b.History.Take(end).Skip(Math.Max(0,end-window))
            .Where(d=>!filter.HasValue || b.Plans[d.Day-1].Kind==filter).ToArray();
        var c=p.Campaigns;
        Check(c!=null && ReferenceEquals(c,p.Campaigns) && p.Net==days.Sum(d=>d.Net) &&
            p.Expenses==days.Sum(d=>d.Expenses) && p.AdCost==c.Total.Advertising.Cost &&
            p.EventCost==c.Total.Events.Cost && p.CampaignCost==c.Total.Added.Cost &&
            p.Policies.Values.Sum(s=>s.Net)==p.Net,"period ledger");
        Check(c.Total.Natural.NewRegulars+c.Total.Added.NewRegulars==p.Policies.Values.Sum(s=>s.NewRegulars??0) &&
            c.Total.Natural.UnseatedRequests+c.Total.Added.UnseatedRequests==p.UnseatedRequests,"other tabs");
        Summary(c.Total,days);
        Check(c.Daily.Count==days.Length && c.ByAd.Count==5 && c.ByUsage.Count==4 && c.ByEvent.Count==4,"keys");
        foreach(var day in days) Summary(c.Daily[day.Day],new[]{day});
        foreach(var pair in c.ByAd) Summary(pair.Value,days.Where(d=>d.Costs.Campaign.Ad==pair.Key));
        foreach(var pair in c.ByEvent) Summary(pair.Value,days.Where(d=>d.Costs.Campaign.EventCost!=0 &&
            (d.Day-1)/30%4==(int)pair.Key));
        foreach(var pair in c.ByUsage) Summary(pair.Value,days.Where(d=>
            d.Visits.Any(v=>v.Source==ArrivalSource.Advertisement)==
                (pair.Key==CampaignUsage.Advertising || pair.Key==CampaignUsage.Combined) &&
            d.Visits.Any(v=>v.Source==ArrivalSource.Event)==
                (pair.Key==CampaignUsage.Event || pair.Key==CampaignUsage.Combined)));
        Check(c.ByUsage.Values.Sum(s=>s.Net)==p.Net && c.ByAd.Values.Sum(s=>s.Net)==p.Net &&
            c.ByEvent.Values.Sum(s=>s.Events.Cost)==p.EventCost,"no duplicate expense");
    }

    static void VerifyWindows(BusinessSave b)
    {
        int end=b.History.Count;
        foreach(int n in new[]{7,30})
        foreach(var kind in new ArrivalKind?[]{null,ArrivalKind.Normal,ArrivalKind.Busy,ArrivalKind.Quiet,
            ArrivalKind.Early,ArrivalKind.Late})
        {
            var a=new BusinessAnalysis(b,n,kind);
            Period(b,a.Current,end,n,kind);
            Check((a.Previous!=null)==(end>=2*n),"previous cutoff");
            if(a.Previous!=null) Period(b,a.Previous,end-n,n,kind);
            Check(a.CampaignCostChange==a.Current.CampaignCost-a.Previous?.CampaignCost &&
                a.AddedVisitChange==a.Current.Campaigns.Total.Added.Visits-a.Previous?.Campaigns.Total.Added.Visits &&
                a.AddedSalesChange==a.Current.Campaigns.Total.Added.Sales-a.Previous?.Campaigns.Total.Added.Sales,
                "previous changes");
        }
    }

    public static string RunAnalysis(string directory)
    {
        root=directory;
        customers=()=>Profiles();
        var old=Load(Guid.NewGuid(),9);
        Check(new BusinessAnalysis(old,7).Current.Campaigns==null,"legacy");
        var b=Load(Guid.NewGuid(),10);
        var empty=new BusinessAnalysis(b,7);
        var satisfied=Guests.ToDictionary(g=>g,g=>new HashSet<int>());
        using var periodsLog=new StreamWriter(Path.Combine(root,"periods.csv"));
        periodsLog.WriteLine("end,group,key,days,combinedDays,dayNet,source,visits,done,full,timeout,closing,"+
            "cancelled,newGuests,newRegulars,requests,met,cost,sales,salesLessCost");
        using var log=new StreamWriter(Path.Combine(root,"days.csv"));
        log.WriteLine("day,ad,event,fee,visits,added,addedSales,sales,expenses,net,newGuests,newRegulars,trim,fallback");
        for(int day=1;day<=120;day++)
        {
            int seasonDay=(day-1)%30+1;
            bool festival=seasonDay>=28 && day!=90;
            var ad=day==2 || seasonDay==28 ? CampaignAd.None : seasonDay==29 ? CampaignAd.Flyer :
                seasonDay==30 ? CampaignAd.Large : day==1 ? CampaignAd.Social :
                day%5==0 ? CampaignAd.None : day>10 && day%3==0 ? CampaignAd.Regulars : CampaignAd.Flyer;
            var advice=b.Suggest(StaffingPolicy.Forecast,4);
            var schedule=day==1 ? advice.Edit(Staff.Take(4).ToDictionary(s=>s,s=>s=="a"?ShiftKind.FullDay:ShiftKind.Off))
                : advice.Schedule;
            if(b.PreviewCampaign(4,schedule,Equipment.None,ad,festival).Issue==CampaignIssue.EventFull)
                ad=CampaignAd.Regulars;
            if(ad!=CampaignAd.None || festival)
                b.SaveCampaign(b.Generation,4,schedule,Equipment.None,ad,festival,ad==CampaignAd.Flyer);
            var draft=new BusinessAnalysis(b,7);
            if(day==6)
            {
                b.Open(b.Generation,4,schedule:schedule);
                var f=b.Floor;
                Check(f.Advance(f.Revision),"arrive");
                var v=f.Queue.First();
                var pick=f.Recommend(v.Id);
                Check(f.Seat(f.Revision,v.Id,1,pick.Employee,pick.Initial) &&
                    f.ConfirmEnd(f.Revision,v.Id) && f.Settle(f.Revision,v.Id)!=null,"cancel");
                Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"auto");
                while(!f.Finished) Check(f.Advance(f.Revision),"advance");
                var live=new BusinessAnalysis(b,7);
                b.Close(b.Generation);
                Period(b,live.Current,5,7,null);
                b.PrepareNext(b.Generation);
            }
            else b.BatchCampaignDay(schedule,Equipment.None);
            var d=b.History.Last();
            foreach(var v in d.Visits)
            {
                if(first.TryAdd(v.Guest,day)) acquired.Add(v.Id);
                if(v.Status==VisitStatus.Completed && v.Satisfaction>=70 &&
                    satisfied[v.Guest].Add(day) && satisfied[v.Guest].Count==3)
                {
                    converted.Add(v.Id);
                    since.Add(v.Guest,day);
                }
            }
            Period(b,draft.Current,day-1,7,null);
            VerifyWindows(b);
            if(day%30==0)
            {
                var c=new BusinessAnalysis(b,30).Current.Campaigns;
                void Write(string group,string key,CampaignSummary item,string source,CampaignTraffic t)
                {
                    periodsLog.WriteLine($"{day},{group},{key},{item.Days},{item.CombinedDays},{item.Net},{source},"+
                        $"{t.Visits},{t.Completed},{t.Full},{t.Timeout},{t.Closing},{t.Cancelled},{t.NewGuests},"+
                        $"{t.NewRegulars},{t.Requests},{t.Met},{t.Cost},{t.Sales},{t.SalesLessCost}");
                }
                Write("period","all",c.Total,"added",c.Total.Added);
                Write("period","all",c.Total,"natural",c.Total.Natural);
                foreach(var pair in c.ByAd)
                    Write("ad",pair.Key.ToString(),pair.Value,"ad",pair.Value.Advertising);
                foreach(var pair in c.ByEvent)
                    Write("event",pair.Key.ToString(),pair.Value,"event",pair.Value.Events);
                foreach(var pair in c.ByUsage)
                    Write("usage",pair.Key.ToString(),pair.Value,"added",pair.Value.Added);
            }
            var s=new BusinessAnalysis(b,7).Current.Campaigns.Daily[day];
            Check(s.FallbackDays==(festival && day<=30?1:0),"spring fallback");
            log.WriteLine($"{day},{ad},{festival},{s.Added.Cost},{d.Visits.Count},{s.Added.Visits},{s.Added.Sales},"+
                $"{s.Sales},{s.Expenses},{s.Net},{s.Natural.NewGuests+s.Added.NewGuests},"+
                $"{s.Natural.NewRegulars+s.Added.NewRegulars},{s.Trimmed},{s.FallbackDays}");
        }
        Period(b,empty.Current,0,7,null);
        Check(acquired.Count==4 && converted.Count==4 && b.History.Sum(d=>d.Count(VisitStatus.Cancelled))>0,"coverage");
        var copy=Load(b.Id);
        VerifyWindows(copy);
        return $"PASS {checks} checks, {periods} periods, {b.History.Count} days, {b.History.Sum(d=>d.Visits.Count)} visits";
    }
}

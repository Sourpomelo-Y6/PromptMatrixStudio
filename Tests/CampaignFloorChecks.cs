using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class CampaignFloorChecks
{
    static readonly string[] Staff = {"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests = Enumerable.Range(1,32).Select(i=>"guest"+i).ToArray();
    static readonly string[] Types = {"A","B","C","D"};
    static readonly string[] Traits = {"ab","cd","ea","bc","de"};
    static readonly string[] Likes = {"abc","cde","eab","bcd"};
    static string[] Features(string s) => s.Select(c=>c.ToString()).ToArray();
    static string Like(string g) => Likes[Array.IndexOf(Guests,g)%4];
    static bool Match(string s,string g) => Traits[Array.IndexOf(Staff,s)].Intersect(Like(g)).Any();
    static NormalPlaySessionV3 Start(string s,string g,string i,uint n) =>
        new NormalPlaySessionV3(Types,i,Match(s,g),n,
            (t,a,r)=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
            (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","台詞","描写"));

    static DailyLedger Book() => new DailyLedger(Staff,Staff.Take(4),equipmentEnabled:true,
        trainingEnabled:true,customers:new CustomerDay(
            Staff.ToDictionary(s=>s,s=>Features(Traits[Array.IndexOf(Staff,s)])),
            Guests.ToDictionary(g=>g,g=>Features(Like(g)))));

    static void Check(bool condition,string label)
    {
        if (!condition) throw new InvalidOperationException(label);
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("expected rejection");
    }

    static void Finish(ManualFloor floor)
    {
        Check(floor.ChangeMode(floor.Revision,ServiceMode.Automatic),"mode");
        for (int i=0;i<60 && !floor.Finished;i++) Check(floor.Advance(floor.Revision),floor.Error);
        Check(floor.Finished,"finish");
    }

    static void Boundaries()
    {
        var book=Book();
        var m=new OpeningConditions.Progress().Next(book.History,book.Customers);
        var natural=new ArrivalBlock(42).Plan(m,Guests,book.History);
        var day=new CampaignDay(book,42,natural,m,Guests,4);
        var offer=day.Select(CampaignAd.Social);
        var advice=offer.Suggest(StaffingPolicy.Forecast,Equipment.None);
        Check(advice.Shortfall>0 && !advice.CanDefer,"funding");
        var schedule=advice.Edit(Staff.Take(4).ToDictionary(s=>s,s=>s=="staff"?ShiftKind.Early:ShiftKind.Off));
        var q=offer.Quote(schedule,Equipment.None);
        Check(q.Issue==CampaignIssue.None && q.Costs.Total==820,"manual quote");
        Check(q.Costs.Shortfall(2320)==0 && q.Costs.Shortfall(2319)==1,"reserve");
        Check(offer.Quote(schedule,Equipment.WaitingArea).Issue==CampaignIssue.InsufficientFunds,"buy");
        Reject(()=>offer.Open(advice.Schedule,Equipment.None,Start,Types,Match));
        Reject(()=>offer.Open(schedule,Equipment.None,Start,Types,Match,defer:true));
        Reject(()=>day.Select(CampaignAd.None,true).Open(schedule,Equipment.None,Start,Types,Match));
        Reject(()=>day.Select(CampaignAd.Regulars).Open(schedule,Equipment.None,Start,Types,Match));
        Check(book.Balance==2500 && book.History.Count==0,"failed opens");
        var f=offer.Open(schedule,Equipment.None,Start,Types,Match);
        Reject(()=>offer.Open(schedule,Equipment.None,Start,Types,Match));
        Check(f.Advance(f.Revision) && f.Seat(f.Revision,f.Queue.First().Id,1,"staff","A"),"manual");
        Finish(f);
        Reject(()=>book.Close(f,_=>throw new InvalidOperationException("mock write failure")));
        Check(book.History.Count==0 && book.Balance==2500,"failed post");
        var r=book.Close(f);
        Check(r.Expenses==820 && book.Balance==2500+r.Sales-820 && book.Close(f)==r,"retry");
        Reject(()=>offer.Suggest(StaffingPolicy.Forecast,Equipment.None));
    }

    public static string Run(string root)
    {
        Boundaries();
        var cases=from seats in new[]{2,3,4,5} from wait in new[]{0,1}
            from seed in new uint[]{1,42,99} from mode in "AUTR" select (seats,wait,seed,mode);
        System.Threading.Tasks.Parallel.ForEach(cases,new System.Threading.Tasks.ParallelOptions
            {MaxDegreeOfParallelism=4},x=>Trial(root,x.seats,x.wait,x.seed,x.mode));
        return "PASS: 96 x 365 days, forecast, staffing, funding, manual service, retry and daily receipts";
    }

    public static string Endurance(string root)
    {
        foreach(int seats in new[]{3,5})
        foreach(uint seed in new uint[]{1,42,99})
        foreach(char mode in "AUTR") Trial(root,seats,1,seed,mode,1000);
        return "PASS 24 x 1000 days with 32 guests";
    }

    static void Trial(string root,int size,int wait,uint seed,char mode,int days=365)
    {
        using var file=new StreamWriter(Path.Combine(root,$"{size}-{wait}-{seed}-{mode}.csv"));
        file.WriteLine("day,kind,extra,fee,profit,done,full,timeout,closing,requests,served,fatigue,levels,balance,ad,events,busy");
        var book=Book();
        var progress=new OpeningConditions.Progress();
        var block=new ArrivalBlock(seed);
        int seats=Math.Min(4,size);
        for(int d=1;d<=days;d++)
        {
            if (d==block.FirstDay+10) block=block.Next();
            var m=progress.Next(book.History,book.Customers);
            var natural=block.Plan(m,Guests,book.History);
            var buy=d switch {5 when wait==1=>Equipment.WaitingArea,15 when size==5=>Equipment.FifthSeat,
                20=>Equipment.RestRoom,_=>Equipment.None};
            var hires=d==8?new[]{"staff5"}:null;
            var day=new CampaignDay(book,seed,natural,m,Guests,seats,buy,hires);
            var ad=CampaignAd.None;
            if(mode=='R') ad=d<5?CampaignAd.Social:(CampaignAd)(d%5);
            if(mode=='T' && natural.Kind==ArrivalKind.Quiet) ad=CampaignAd.Flyer;
            int early=natural.Times.Count(t=>t<8);
            int capacity=d>=15?size:seats;
            bool spare=2*Math.Min(capacity,day.BaseAdvice.EarlyCount)-early>=2 ||
                2*Math.Min(capacity,day.BaseAdvice.LateCount)-(natural.Times.Count-early)>=2;
            if(mode=='U' && spare) ad=CampaignAd.Flyer;
            if(capacity>=4) Check(day.SuggestSpread==spare,"spare");
            if(capacity==2) Check(day.ExtraEmployee==null,"no extra employee");
            bool festival=mode=='R' && day.Calendar.Active;
            var offer=day.Select(ad,festival,ad==CampaignAd.Flyer && mode!='R');
            if(offer.Plan.Issue==CampaignIssue.EventFull) offer=day.Select(ad);
            if(offer.Plan.Issue!=CampaignIssue.None) offer=day.Select(CampaignAd.None,festival);
            var advice=offer.Suggest(StaffingPolicy.Forecast,buy,hires);
            if(advice.Shortfall>0)
            {
                offer=day.Select(CampaignAd.None);
                advice=offer.Suggest(StaffingPolicy.Forecast,buy,hires);
            }
            var plan=offer.Plan;
            var schedule=advice.Schedule;
            if(mode=='T' && plan.Ad==CampaignAd.Flyer)
            {
                string id=schedule.Shifts.FirstOrDefault(p=>p.Value.Kind==ShiftKind.Off && p.Value.Fatigue<100).Key;
                if(id!=null) schedule=advice.Edit(new Dictionary<string,ShiftKind>{{id,ShiftKind.FullDay}});
            }
            var expected=StaffingAdvice.Create(book,StaffingPolicy.Forecast,seats,
                plan.Arrivals.Count>=10?ArrivalKind.Busy:natural.Kind,Guests,m,buy,hires);
            Check(expected.Schedule.Shifts.All(p=>advice.Schedule.Shifts[p.Key].Kind==p.Value.Kind),"staffing");
            Check(advice.Costs.Total==expected.Costs.Total+plan.Total,"suggestion price");
            var demand=offer.Demand(schedule);
            Check(demand.Early==plan.Forecast.Times.Count(t=>t<8) &&
                demand.Late==plan.Forecast.Times.Count(t=>t>=8),"time bands");
            Check(demand.RequestsOffShift==Enumerable.Range(0,plan.Arrivals.Count).Count(i=>
                plan.Forecast.PreferredEmployees[i]!=null &&
                schedule.Shifts[plan.Forecast.PreferredEmployees[i]].StatusAt(plan.Forecast.Times[i])!=ShiftStatus.Available),
                "off shift requests");
            var quote=offer.Quote(schedule,buy);
            long ordinary=book.Quote(schedule,buy).Total;
            long opening=book.Balance;
            Check(quote.Issue==CampaignIssue.None && quote.Costs.Total==ordinary+plan.Total,"quote");
            if(plan.Total==0) Check(ReferenceEquals(plan.Forecast,natural),"unchanged forecast");
            var floor=offer.Open(schedule,buy,Start,Types,Match);
            Check(book.CurrentCosts.Total==quote.Costs.Total && floor.SeatCount==capacity,"open");
            Finish(floor);
            var r=book.Close(floor);
            Check(book.Close(floor)==r && book.History.Count==d && r.Expenses==ordinary+plan.Total &&
                book.Balance==opening+r.Sales-r.Expenses && r.Costs.Campaign.AdCost==plan.AdCost &&
                r.Costs.Campaign.EventCost==plan.EventCost,"accounting");
            Check(r.Visits.Count==plan.Arrivals.Count && r.Visits.Count<=15,"arrival count");
            for(int i=0;i<r.Visits.Count;i++)
            {
                var v=r.Visits[i];
                Check(v.Guest==plan.Forecast.Guests[i] && v.Arrival==plan.Forecast.Times[i] &&
                    v.Source==plan.Arrivals[i].Source && floor.Visits[i].Source==v.Source,"arrival");
                if(v.Status==VisitStatus.Completed)
                    Check(v.PreferredEmployee==plan.Forecast.PreferredEmployees[i],"request");
            }
            var requests=r.Visits.Where(v=>v.Status==VisitStatus.Completed && v.PreferredEmployee!=null).ToArray();
            int levels=r.NextTraining.Values.Sum(t=>t.Service.Level+t.Speed.Level+t.Stamina.Level);
            file.WriteLine($"{d},{natural.Kind},{plan.AdCount+plan.EventCount},{plan.Total},{r.Net},"+
                $"{r.Count(VisitStatus.Completed)},{r.Count(VisitStatus.Full)},{r.Count(VisitStatus.Timeout)},"+
                $"{r.Count(VisitStatus.Closing)},{requests.Length},{requests.Count(v=>v.Employee==v.PreferredEmployee)},"+
                $"{r.NextFatigue.Values.Sum()},{levels},{r.Closing},{plan.Ad},{plan.EventCount},{plan.StaffingKind}");
        }
        if(days==1000)
        {
            using var distribution=new StreamWriter(Path.Combine(root,$"{size}-{wait}-{seed}-{mode}-staff.csv"));
            distribution.WriteLine("id,completed,requests,met,first");
            var done=book.History.SelectMany(d=>d.Visits.Where(v=>v.Status==VisitStatus.Completed)
                .Select(v=>(d.Day,v.Employee,v.PreferredEmployee))).ToArray();
            foreach(var id in Staff)
            {
                var preferred=done.Where(v=>v.PreferredEmployee==id).ToArray();
                distribution.WriteLine($"{id},{done.Count(v=>v.Employee==id)},{preferred.Length},{preferred.Count(v=>v.Employee==id)},{preferred.FirstOrDefault().Day}");
            }
        }
        Check(book.TotalNet+2500==book.Balance,"cumulative");
    }
}

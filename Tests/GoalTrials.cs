using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class GoalTrials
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

    static DailyLedger Book(string[] roster) => new DailyLedger(Staff,Staff.Take(4),equipmentEnabled:true,
        trainingEnabled:true,customers:new CustomerDay(
            Staff.ToDictionary(s=>s,s=>Features(Traits[Array.IndexOf(Staff,s)])),
            roster.ToDictionary(g=>g,g=>Features(Like(g)))));

    static void Check(bool condition,string label)
    {
        if (!condition) throw new InvalidOperationException(label);
    }

    static void Finish(ManualFloor floor)
    {
        Check(floor.ChangeMode(floor.Revision,ServiceMode.Automatic),"mode");
        for (int i=0;i<60 && !floor.Finished;i++) Check(floor.Advance(floor.Revision),floor.Error);
        Check(floor.Finished,"finish");
    }

    public static string CheckCap()
    {
        var team=StaffGrowth.Candidates(Staff).Values.ToArray();
        int first=0;
        for(int d=1;d<=10000;d++)
        {
            team=team.Select(s=>s.Settle(d,ShiftKind.FullDay,3,3)).ToArray();
            if(team.All(s=>s.Service.Level+s.Speed.Level+s.Stamina.Level==3*StaffAbility.Maximum))
            {
                if(first==0) first=d;
                if(d==first+30) return $"PASS all capped day {first}, unchanged through {d}";
            }
            else Check(first==0,"cap lost");
        }
        throw new Exception("cap not reached");
    }

    public static string Run(string root)
    {
        using var output = new StreamWriter(Path.Combine(root,"days.csv"));
        output.WriteLine("guests,size,seed,mode,day,seats,net,visits,done,sat,wait,regular,requests,met,uniqueNew,levels,grown,ads,events,season,active,top,team");
        int count=0;
        foreach(int n in new[]{4,32})
        foreach(int size in new[]{3,4,5})
        foreach(uint seed in new uint[]{1,42,99})
        foreach(string mode in new[]{"base","price","quality","fast","regular","train","ads","spread","quiet"})
        {
            Trial(output,Guests.Take(n).ToArray(),size,seed,mode,seed==42?1000:365);
            count++;
        }
        return $"PASS {count} trials";
    }

    internal static void Trial(StreamWriter output,string[] roster,int size,uint seed,string mode,int days,
        Action<DailyResult,CustomerMorning> observe = null, Action<DailyLedger> morningAction = null,
        Action<DailyLedger,ManualFloor> during = null, Action<DailyLedger,ManualFloor> beforeClose = null)
    {
        var book=Book(roster);
        var progress=new OpeningConditions.Progress();
        var block=new ArrivalBlock(seed);
        var seen=new HashSet<string>();
        int seats=Math.Min(size,4);
        for(int d=1;d<=days;d++)
        {
            morningAction?.Invoke(book);
            if(d==block.FirstDay+10) block=block.Next();
            var morning=progress.Next(book.History,book.Customers);
            var natural=block.Plan(morning,roster,book.History);
            var buy=d switch {5=>Equipment.WaitingArea,15 when size==5=>Equipment.FifthSeat,
                20=>Equipment.RestRoom,_=>Equipment.None};
            var hires=d==8?new[]{"staff5"}:null;
            var day=new CampaignDay(book,seed,natural,morning,roster,seats,buy,hires);
            int early=natural.Times.Count(t=>t<8), capacity=d>=15?size:seats;
            bool spare=2*Math.Min(capacity,day.BaseAdvice.EarlyCount)-early>=2 ||
                2*Math.Min(capacity,day.BaseAdvice.LateCount)-(natural.Times.Count-early)>=2;
            bool quiet=mode=="quiet" && natural.Kind==ArrivalKind.Quiet;
            bool spread=quiet || (mode=="spread" && spare);
            bool festival=mode=="ads" && day.Calendar.Active;
            var offer=day.Select(spread || mode=="ads"?CampaignAd.Flyer:CampaignAd.None,festival,spread);
            if(offer.Plan.Issue!=CampaignIssue.None) offer=day.Select(CampaignAd.None,festival);
            var policy=mode=="regular"?StaffingPolicy.Regulars:StaffingPolicy.Forecast;
            var advice=offer.Suggest(policy,buy,hires);
            if(advice.Shortfall>0)
            {
                offer=day.Select(CampaignAd.None);
                advice=offer.Suggest(policy,buy,hires);
            }
            var schedule=advice.Schedule;
            if(quiet && offer.Plan.Ad==CampaignAd.Flyer)
            {
                string id=schedule.Shifts.FirstOrDefault(p=>p.Value.Kind==ShiftKind.Off && p.Value.Fatigue<100).Key;
                if(id!=null) schedule=advice.Edit(new Dictionary<string,ShiftKind>{{id,ShiftKind.FullDay}});
            }
            var service=mode=="fast"?ServicePolicy.Turnover:mode=="price"?ServicePolicy.UnitPrice:ServicePolicy.Standard;
            var training=schedule.Shifts.Keys.ToDictionary(id=>id,id=>mode=="quality"?TrainingPolicy.Service:
                mode=="train"?(TrainingPolicy)(1+(Array.IndexOf(Staff,id)+(d-1)/7)%3):TrainingPolicy.Balanced);
            var before=(CustomerDay)book.Customers;
            var floor=offer.Open(schedule,buy,Start,Types,Match,service,training);
            during?.Invoke(book,floor);
            Finish(floor);
            beforeClose?.Invoke(book,floor);
            var r=book.Close(floor);
            observe?.Invoke(r, ((CustomerDay)book.Customers).Morning);
            Check(floor.SeatCount==capacity && book.TotalNet+2500==book.Balance,"ledger");
            var done=r.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
            var req=done.Where(v=>v.PreferredEmployee!=null).ToArray();
            int levels=r.NextTraining.Values.Sum(t=>t.Service.Level+t.Speed.Level+t.Stamina.Level);
            int grown=r.NextTraining.Count(p=>p.Value.Service.Level+p.Value.Speed.Level+p.Value.Stamina.Level>60);
            output.WriteLine(string.Join(",",new object[]{roster.Length,size,seed,mode,d,capacity,r.Net,r.Visits.Count,
                done.Length,done.Sum(v=>v.Satisfaction.Value),done.Sum(v=>v.SeatedAt.Value-v.Arrival),
                done.Count(v=>before.Morning.RegularSince(v.Guest)<d),req.Length,req.Count(v=>v.Employee==v.PreferredEmployee),
                r.Visits.Count(v=>seen.Add(v.Guest)),levels,grown,offer.Plan.AdCount,offer.Plan.EventCount,
                day.Calendar.Season,day.Calendar.Active?1:0,req.GroupBy(v=>v.PreferredEmployee).Select(g=>g.Count()).DefaultIfEmpty().Max(),
                done.Select(v=>v.Employee).Distinct().Count()}));
        }
    }
}

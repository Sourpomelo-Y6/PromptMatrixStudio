using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class BusinessBalanceChecks
{
    private static readonly string[] Types={"A","B","C","D"};
    private static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    private static readonly string[] Guests={"match","other","third","fourth"};
    private static bool Match(string s,string g)=>g=="match" || s=="staff2";
    private static NormalPlaySessionV3 Start(string s,string g,string i,uint n)=>
        new NormalPlaySessionV3(Types,i,Match(s,g),n,
            (t,a,r)=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
            (a,b,c,d)=>new NormalPlayAsset($"{a}-{b}-{c}-{d%3+1}","mock.png","台詞","描写"));
    private static int days,visits;
    private sealed class Series
    {
        public readonly DailyLedger Book=new DailyLedger();
        public readonly List<ArrivalPlan> Plans=new List<ArrivalPlan>();
        public readonly List<int> Fifth=new List<int>();
        public readonly List<int> Completed=new List<int>();
        public readonly List<int> Rescued=new List<int>();
    }

    private static Series Play(StreamWriter log,uint seed,int seats,int staff,string policy,Series fixedPlans=null,
        Series before=null,bool weighted=true)
    {
        var s=new Series();
        var b=s.Book;
        var block=new ArrivalBlock(seed);
        for(int day=1;day<=30;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var morning=new OpeningConditions(new ServiceRecords(b.History,day-1));
            var p=fixedPlans==null ? block.Plan(morning,Guests,b.History,weighted) : fixedPlans.Plans[day-1];
            s.Plans.Add(p);
            bool buy=!b.OwnsWaitingArea && (policy=="First" || (policy=="Signal" &&
                (p.Kind==ArrivalKind.Late || p.Kind==ArrivalKind.Busy))) && b.Quote(true).Shortfall(b.Balance)==0;
            var f=p.Open(Staff.Take(staff),Start,b.NextSeed,Math.Min(4,seats),b.Quote(buy).Capacity,Types,Match);
            if(seats==5) f.EnableTestSeat();
            f.SetOpening(morning,4);
            b.Open(f,buy);
            if(!f.ChangeMode(f.Revision,ServiceMode.Automatic)) throw new Exception("mode");
            for(int i=0;i<60 && !f.Finished;i++)
                if(!f.Advance(f.Revision)) throw new Exception(f.Error);
            var result=b.Close(f);
            if(!f.Visits.Select(v=>v.Guest).SequenceEqual(p.Guests) ||
               !f.Visits.Select(v=>v.Arrival).SequenceEqual(p.Times)) throw new Exception("arrivals");
            int fifth=f.Visits.Count(v=>v.Seat==5);
            if(staff==4 && fifth!=0) throw new Exception("staff");
            int rescued=0;
            if(before!=null)
            {
                var old=before.Book.History[day-1];
                for(int i=0;i<result.Visits.Count;i++)
                {
                    var prior=old.Visits[i];
                    var now=result.Visits[i];
                    if(prior.Guest!=now.Guest) throw new Exception("guest");
                    if(now.Status==VisitStatus.Completed &&
                        (prior.Status==VisitStatus.Full || prior.Status==VisitStatus.Timeout)) rescued++;
                }
                if(staff==4 && (old.Sales!=result.Sales || f.Completed!=before.Completed[day-1]))
                    throw new Exception("no fifth employee");
            }
            s.Fifth.Add(fifth);
            s.Rescued.Add(rescued);
            s.Completed.Add(f.Completed);
            days++;
            visits+=f.Visits.Count;
            var requests=result.Visits.Where(v=>v.PreferredEmployee!=null && v.Status==VisitStatus.Completed).ToArray();
            int regular=p.Guests.Count(g=>morning.Preferred(g)!=null);
            int regularIds=Guests.Count(g=>morning.Preferred(g)!=null);
            if(regularIds>0 && regularIds<Guests.Length && regular==p.Guests.Count && fixedPlans==null)
                throw new Exception("nonregular");
            log.WriteLine($"{seed},{seats},{staff},{policy},{(fixedPlans==null?"Live":"Fixed")},{weighted},{day},{p.Kind},{result.Visits.Count},"+
                $"{f.Completed},{result.Count(VisitStatus.Full)},{result.Count(VisitStatus.Timeout)},{result.Count(VisitStatus.Closing)},"+
                $"{result.Sales},{result.Expenses},{result.Net},{b.Balance},{fifth},{rescued},{regularIds},{regular},{requests.Length},{requests.Count(v=>v.Employee==v.PreferredEmployee)}");
        }
        if(b.History.Sum(d=>d.Visits.Count)!=225 || b.TotalNet+1000!=b.Balance) throw new Exception("ledger");
        return s;
    }

    public static string Run(string root)
    {
        using var log=new StreamWriter(Path.Combine(root,"days.csv"));
        using var offers=new StreamWriter(Path.Combine(root,"waiting.csv"));
        using var windows=new StreamWriter(Path.Combine(root,"windows.csv"));
        log.WriteLine("Seed,Seats,Staff,Policy,Mode,Weighted,Day,Kind,Visits,Completed,Full,Timeout,Closing,Sales,Expenses,Net,Balance,Fifth,Rescued,RegularIds,Regular,Requests,Met");
        offers.WriteLine("Seed,Seats,Mode,Policy,PurchaseDay,Gain,Completed");
        windows.WriteLine("Seed,Staff,Waiting,FirstDay,Improved,Rescued,Added,ExtraSales,VsFourStaff,Fifth");
        for(uint seed=1;seed<=30;seed++)
        {
            Series standard=null,expandedWaiting=null;
            foreach(int seats in new[]{2,3,4})
            {
                var none=Play(log,seed,seats,4,"None");
                if(seats==4) standard=none;
                foreach(bool same in new[]{true,false})
                foreach(string policy in new[]{"First","Signal"})
                {
                    var next=Play(log,seed,seats,4,policy,same?none:null);
                    if(seats==4 && same && policy=="First") expandedWaiting=next;
                    int purchase=next.Book.History.Single(d=>d.Costs.Purchase>0).Day;
                    offers.WriteLine($"{seed},{seats},{(same?"Fixed":"Live")},{policy},{purchase},{next.Book.Balance-none.Book.Balance},{next.Completed.Sum()-none.Completed.Sum()}");
                }
            }
            Play(log,seed,4,4,"None",weighted:false);
            foreach(string policy in new[]{"None","First"})
            {
                var current=policy=="None"?standard:expandedWaiting;
                foreach(int staff in new[]{4,5})
                {
                    var four=staff==4?current:Play(log,seed,4,5,policy,standard);
                    var five=Play(log,seed,5,staff,policy,standard,four);
                    for(int start=0;start<30;start+=5)
                    {
                        var index=Enumerable.Range(start,5).ToArray();
                        long Sales(Series s)=>index.Sum(i=>s.Book.History[i].Sales);
                        int improved=index.Count(i=>five.Rescued[i]>0 && five.Fifth[i]>0 && five.Completed[i]>four.Completed[i]);
                        int added=index.Sum(i=>five.Completed[i]-four.Completed[i]);
                        windows.WriteLine($"{seed},{staff},{(policy=="None"?2:3)},{start+1},{improved},{index.Sum(i=>five.Rescued[i])},{added},{Sales(five)-Sales(four)},{Sales(five)-Sales(current)},{index.Sum(i=>five.Fifth[i])}");
                    }
                }
            }
        }
        if(days!=19800 || visits!=148500) throw new Exception("coverage");
        return $"PASS {days} days, {visits} visits, 360 waiting pairs, 720 five-day windows";
    }
}

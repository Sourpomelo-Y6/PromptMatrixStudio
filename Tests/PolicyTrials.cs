using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static partial class PolicyTrials
{
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};

    static void Trial(StreamWriter output,uint seed,int size,string assets, string order,string policy,
        Func<string,ServicePolicy> select,string[] policies)
    {
        bool Match(string s,string g)=>g=="match" || s=="staff2";

        bool Available(string t,string a,string r)=>assets switch
        {
            "Standard"=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
            "Single"=>t=="A",
            "MatchOnly"=>t=="A" && a==NormalPlayRulesV2.Match,
            _=>throw new ArgumentException()
        };
        NormalPlaySessionV3 Start(string s,string g,string i,uint n)=>new NormalPlaySessionV3(
            Types,i,Match(s,g),n,Available,(a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","台詞","描写"));
        var book=new DailyLedger(Staff.Take(size),Staff.Take(Math.Min(size,4)),equipmentEnabled:true);
        var block=new ArrivalBlock(seed);
        int index=0;
        for(int day=1;day<=365;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var m=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(m,Guests,book.History);
            char code=index<order.Length?order[index]:'-';
            Equipment buy=code switch
            {
                'W'=>Equipment.WaitingArea, 'C'=>Equipment.Comfort,
                'S'=>Equipment.FifthSeat, 'R'=>Equipment.RestRoom, _=>Equipment.None
            };
            var advice=StaffingAdvice.Create(book,StaffingPolicy.Forecast,4,p.Kind,Guests,m,buy,
                code=='H'?new[]{"staff5"}:null);
            if(code!='-' && book.Balance-advice.Costs.Total<1500)
            {
                code='-';
                buy=Equipment.None;
                advice=StaffingAdvice.Create(book,StaffingPolicy.Forecast,4,p.Kind,Guests,m);
            }
            if(code!='-') index++;
            ManualFloor Play(string candidate,bool post,ArrivalPlan plan,OpeningConditions morning,StaffingAdvice roster)
            {
                Current=candidate;
                var f=plan.Open(roster.Schedule.Shifts.Keys,Start,book.NextSeed,4,roster.Costs.Capacity,Types,Match,select(candidate));
                f.SetOpening(morning,5);
                f.SetSchedule(roster.Schedule);
                if(post) book.Open(f,buy);
                else f.ApplyEquipment(roster.Costs);
                if(!f.ChangeMode(f.Revision,ServiceMode.Automatic)) throw new Exception("mode");
                for(int step=0;!f.Finished && step<60;step++)
                    if(!f.Advance(f.Revision)) throw new Exception(f.Error);
                var visits=f.Visits;
                int Count(VisitStatus status)=>visits.Count(v=>v.Status==status);
                int lost=Count(VisitStatus.Timeout)+Count(VisitStatus.Full)+Count(VisitStatus.Closing);
                if(!f.Finished || f.Completed+lost!=plan.Guests.Count || visits.Count!=plan.Guests.Count)
                    throw new Exception("incomplete");
                var done=visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
                int steps=done.Sum(v=>v.History.Count);
                int score=done.Sum(v=>v.Score.Total);
                int regular=visits.Count(v=>morning.RegularSince(v.Guest).HasValue);
                output.WriteLine($"{seed},{assets},{size},{day},{p.Kind},{index==order.Length},{candidate},{(post?"year":"fixed")},{visits.Count},{done.Length},{Count(VisitStatus.Timeout)},{Count(VisitStatus.Full)},{Count(VisitStatus.Closing)},{steps},{score},{regular},{f.Sales},{roster.Costs.Total}");
                return f;
            }
            if(policy=="Standard")
                foreach(var other in policies.Skip(1)) Play(other,false,p,m,advice);
            CrossCheck(size,policy,day,p,m,advice,Play);
            var actual=Play(policy,true,p,m,advice);
            var d=book.Close(actual);
            if(d.Policy!=select(policy)) throw new Exception("posted policy");
            if(d.Expenses!=advice.Costs.Total || d.Sales!=actual.Sales || d.Closing<0)
                throw new Exception("accounting");
        }
        if(index!=order.Length || book.Balance!=2500+book.TotalNet) throw new Exception("year");
    }

    static partial void CrossCheck(int size,string policy,int day,ArrivalPlan plan,OpeningConditions morning,
        StaffingAdvice roster,Func<string,bool,ArrivalPlan,OpeningConditions,StaffingAdvice,ManualFloor> play);

    internal static string Current;
    static string[] Policies={"Standard","NoSwitch","Fast","Price"};
    public static void Run(string root) => Run(root,Policies,_=>ServicePolicy.Standard);

    public static void VerifyPolicies(string root) =>
        Run(root,new[]{"Standard","Queue","Price"},name=>name switch
        {
            "Standard"=>ServicePolicy.Standard,
            "Queue"=>ServicePolicy.Turnover,
            "Price"=>ServicePolicy.UnitPrice,
            _=>throw new ArgumentException(nameof(name))
        });

    static void Run(string root,string[] policies,Func<string,ServicePolicy> select)
    {
        using var output=new StreamWriter(Path.Combine(root,"days.csv"));
        output.WriteLine("seed,assets,size,day,kind,ready,policy,mode,n,done,timeout,full,closing,steps,score,regular,sales,cost");
        foreach(string assets in new[]{"Standard","Single","MatchOnly"})
        foreach(uint seed in new uint[]{1,42,99})
        foreach(int size in new[]{2,4,5})
        foreach(var policy in policies)
            Trial(output,seed,size,assets,size==5?"HWSCR":"",policy,select,policies);
    }
}

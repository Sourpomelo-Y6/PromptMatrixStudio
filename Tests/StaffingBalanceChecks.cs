using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class StaffingBalanceChecks
{
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};

    static void Trial(StreamWriter output,uint seed,int size,string assets)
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
        var book=new DailyLedger(Staff.Take(size),Staff.Take(Math.Min(size,4)));
        var block=new ArrivalBlock(seed);
        long low=book.Balance;
        int stopped=0, caps=0;
        for(int day=1;day<=365;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var m=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(m,Guests,book.History);
            StaffingAdvice Suggest(StaffingPolicy policy,bool hire=false)=>StaffingAdvice.Create(book,
                policy,4,p.Kind,Guests,m,hires:hire?new[]{"staff5"}:null);
            var choice=Suggest(StaffingPolicy.Forecast);
            if(size==5 && book.HiredOn.Count==4)
            {
                var extra=Suggest(StaffingPolicy.Forecast,true);
                if(extra.Shortfall==0) choice=extra;
            }
            if(choice.Shortfall>0) choice=Suggest(StaffingPolicy.Economy);
            if(choice.Shortfall>0 && !choice.CanDefer) { stopped=day; break; }
            var f=p.Open(choice.Schedule.Shifts.Keys,Start,book.NextSeed,4,2,Types,Match);
            f.SetOpening(m,5);
            f.SetSchedule(choice.Schedule);
            book.Open(f,defer:choice.CanDefer);
            if(!f.ChangeMode(f.Revision,ServiceMode.Automatic)) throw new Exception("mode");
            for(int step=0;!f.Finished && step<60;step++)
                if(!f.Advance(f.Revision)) throw new Exception(f.Error);
            var d=book.Close(f);
            if(d.Day!=day || d.Expenses!=choice.Costs.Total || d.Closing< -DailyLedger.DebtLimit ||
                d.Visits.Count!=p.Guests.Count || d.Schedule.Shifts.All(x=>x.Value.Kind==ShiftKind.Off))
                throw new Exception("day");
            if(d.RecoveredBeforeOpening && (!book.History[day-2].NextFatigue.Values.All(x=>x==100)
                || !d.Schedule.Shifts.Values.All(x=>x.Fatigue==50))) throw new Exception("recovery");
            caps+=d.NextFatigue.Values.Count(x=>x==100);
            low=Math.Min(low,d.Closing);
        }
        var days=book.History;
        if(days.Sum(d=>d.Net)+2500!=book.Balance) throw new Exception("cash");
        output.WriteLine($"{seed},{assets},{size},{book.HiredOn.Count},{days.Count},{stopped},"+
            $"{days.Sum(d=>d.Visits.Count)},{days.Sum(d=>d.Count(VisitStatus.Completed))},{caps},"+
            $"{days.Count(d=>d.RecoveredBeforeOpening)},{days.Count(d=>d.Deferred)},{low},{book.Balance}");
        output.Flush();
    }

    public static string Run(string root)
    {
        using var output=new StreamWriter(Path.Combine(root,"balance.csv"));
        output.WriteLine("Seed,Assets,Target,FinalStaff,Days,BlockedDay,Visits,Done,Caps,Recovery,Deferred,Low,Balance");
        foreach(string assets in new[]{"Standard","Single","MatchOnly"})
        foreach(int size in new[]{1,2,4,5})
        foreach(uint seed in new uint[]{1,42,99}) Trial(output,seed,size,assets);
        return "PASS 36 scenarios (see BlockedDay for funding limits)";
    }
}

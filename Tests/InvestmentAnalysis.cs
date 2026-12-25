using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class InvestmentAnalysis
{
    internal static bool NoSwitch, PreferMatch;
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};

    static void Trial(StreamWriter output,uint seed,int size,string assets, StreamWriter log, StreamWriter daily, bool year=false)
    {
        bool Match(string s,string g)=>g=="match" || s=="staff2";
        string variant=assets;
        bool Available(string t,string a,string r)=>variant switch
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
        long sales=0,wages=0,retainers=0,hiring=0,fatigue=0;
        long low=book.Balance;
        int stopped=0, caps=0;
        for(int day=1;day<=365;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var m=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(m,Guests,book.History);
            bool buy=year && day==2;
            StaffingAdvice Suggest(StaffingPolicy policy,bool hire=false)=>StaffingAdvice.Create(book,
                policy,4,p.Kind,Guests,m,buy,hires:hire?new[]{"staff5"}:null);
            var choice=Suggest(StaffingPolicy.Forecast);
            if((!year || day==3) && size==5 && book.HiredOn.Count==4)
            {
                var extra=Suggest(StaffingPolicy.Forecast,true);
                if(extra.Shortfall==0) choice=extra;
            }
            if(choice.Shortfall>0) choice=Suggest(StaffingPolicy.Economy);
            if(choice.Shortfall>0 && !choice.CanDefer) { stopped=day; break; }
            var seedToday=book.NextSeed;
            int cap=choice.Costs.Capacity;
            ManualFloor Play(string label,string material,int seats,int capacity,int patience,bool post=false)
            {
                variant=material;
                NoSwitch=label=="NoSwitch" || label=="Both";
                PreferMatch=label=="PreferMatch" || label=="Both";
                var floor=new ManualFloor(choice.Schedule.Shifts.Keys,p.Guests,Start,seedToday,seats,
                    capacity:capacity,patience:patience,schedule:p.Times.ToArray(),interactions:Types,affinity:Match);
                floor.SetOpening(m,5);
                var schedule=choice.Schedule;
                if(label.StartsWith("Full"))
                    schedule=new WorkSchedule(schedule.Shifts.ToDictionary(x=>x.Key,x=>x.Value.Fatigue==100
                        ? x.Value : new EmployeeShift(ShiftKind.FullDay,x.Value.Fatigue)));
                floor.SetSchedule(schedule);
                if(post) book.Open(floor,buy,defer:choice.CanDefer);
                if(!floor.ChangeMode(floor.Revision,ServiceMode.Automatic)) throw new Exception("mode");
                for(int step=0;!floor.Finished && step<60;step++)
                    if(!floor.Advance(floor.Revision)) throw new Exception(floor.Error);
                if(!floor.Finished) throw new Exception("unfinished");
                if(size==5) foreach(var v in floor.Visits)
                {
                    var s=v.Score;
                    var actions=v.History==null?"":string.Join("|",v.History.Select(e=>e.Action?.ActionId??"switch"));
                    log.WriteLine($"{seed},{label},{day},{v.Number},{v.Guest},{v.Arrival},{v.SeatedAt},{v.Status},{(int)v.WaitReasons},{v.Trace},{v.Paid??0},{s?.Total},{s?.BaseFee},{s?.End},{s?.Reactions},{s?.Special},{s?.Burden},{s?.Ending},{v.History?.Count},{actions},{v.Advice?.PreferredEmployee},{s?.Affinity},{s?.Intimacy},{s?.Excitement},{(m.RegularSince(v.Guest).HasValue?1:0)},{schedule.Shifts.Values.Count(x=>x.Kind==ShiftKind.FullDay)}");
                }
                return floor;
            }
            // Each comparison starts from the same morning. Only the baseline reaches the ledger.
            if(year)
            {
                Play("Full4",assets,4,cap,4);
                Play("Full5",assets,5,cap,4);
                Play("Seat5",assets,5,cap,4);
                Play("QueuePlus",assets,4,cap+1,4);
                Play("Patience5",assets,4,cap,5);
            }
            else if(size==5 && assets=="Standard")
            {
                Play("NoSwitch",assets,4,cap,4);
                Play("PreferMatch",assets,4,cap,4);
                Play("Both",assets,4,cap,4);
                Play("FixedMatch","MatchOnly",4,cap,4);
                Play("FixedSingle","Single",4,cap,4);
            }
            var f=Play(year?"Year":assets,assets,4,cap,4,true);
            var d=book.Close(f);
            daily.WriteLine($"{seed},{(year?"Year":assets)},{size},{day},{d.Sales},{d.Closing},{d.Count(VisitStatus.Completed)},{d.Count(VisitStatus.Timeout)},{d.Count(VisitStatus.Full)},{d.Count(VisitStatus.Closing)},{d.Schedule.Shifts.Values.Count(x=>x.Kind==ShiftKind.Off)},{d.NextFatigue.Values.Min()},{d.NextFatigue.Values.Max()},{(d.RecoveredBeforeOpening?1:0)}");
            sales+=d.Sales; wages+=d.Costs.Wages; retainers+=d.Costs.Retainers; hiring+=d.Costs.Hiring;
            fatigue+=d.NextFatigue.Values.Sum();
            if(year && day==365 && (book.Balance!=825480 || book.TotalSales!=1273660 ||
                book.History.Sum(x=>x.Count(VisitStatus.Timeout))!=366)) throw new Exception("year");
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
        output.WriteLine($"{seed},{(year?"Year":assets)},{size},{book.HiredOn.Count},{days.Count},{stopped},"+
            $"{days.Sum(d=>d.Visits.Count)},{days.Sum(d=>d.Count(VisitStatus.Completed))},{caps},"+
            $"{days.Count(d=>d.RecoveredBeforeOpening)},{days.Count(d=>d.Deferred)},{low},{book.Balance},{sales},{wages},{retainers},{hiring},{fatigue},{days.Sum(x=>x.Expenses)-wages-retainers-hiring}");
        output.Flush();
    }

    public static string Run(string root)
    {
        using var output=new StreamWriter(Path.Combine(root,"balance.csv"));
        using var daily=new StreamWriter(Path.Combine(root,"days.csv"));
        daily.WriteLine("Seed,Assets,Target,Day,Sales,Balance,Done,Timeout,Full,Closing,Off,Min,Max,Recovery");
        using var log=new StreamWriter(Path.Combine(root,"visits.csv"));
        log.WriteLine("Seed,Case,Day,Number,Guest,Arrival,Seated,Status,Reasons,Trace,Paid,Score,Base,End,Reactions,Special,Burden,Ending,Steps,Actions,Preferred,Affinity,Intimacy,Excitement,Regular,FullDay");
        output.WriteLine("Seed,Assets,Target,FinalStaff,Days,BlockedDay,Visits,Done,Caps,Recovery,Deferred,Low,Balance,Sales,Wages,Retainers,Hiring,Fatigue,Other");
        foreach(string assets in new[]{"Standard","Single","MatchOnly"})
        foreach(int size in new[]{1,2,4,5})
        foreach(uint seed in new uint[]{1,42,99}) Trial(output,seed,size,assets,log,daily);
        Trial(output,42,5,"Standard",log,daily,true);
        return "PASS 36 scenarios + annual reference and paired comparisons";
    }
}

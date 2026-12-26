using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class EquipmentTrials
{
    internal static bool PreferMatch;
    static bool targeted;
    internal static int OffBonus, RestBonus;
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};

    static void Trial(StreamWriter output,uint seed,int size,string assets, string order)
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

        long spent=0;
        string owned="";
        for(int day=1;day<=365;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var m=new OpeningConditions(new ServiceRecords(book.History,day-1));
            var p=block.Plan(m,Guests,book.History);
            RestBonus=owned.Contains('R')?20:0;
            var next=owned.Length<order.Length?order[owned.Length]:'-';
            int Price(char code)=>code switch {'C'=>1800,'S'=>3000,'Q'=>500,'R' or 'O'=>800,_=>0};
            int Upkeep(string keys)=>keys.Sum(c=>c switch {'C'=>30,'S'=>20,'Q'=>10,'R' or 'O'=>5,_=>0});
            StaffingAdvice Quote(char code)=>StaffingAdvice.Create(book,StaffingPolicy.Forecast,
                (owned.Contains('S') || code=='S') && (!targeted || p.Kind==ArrivalKind.Busy)?5:4,p.Kind,Guests,m,code=='W',code=='H'?new[]{"staff5"}:null);
            var choice=Quote(next);
            long cash=book.Balance-spent;
            if(choice.Costs.Total+Price(next)+Upkeep(owned+next)>cash)
            {
                next='-';
                choice=Quote(next);
            }
            if(next!='-') owned+=next;
            int extra=Price(next)+Upkeep(owned);
            if(choice.Costs.Total+extra>cash) throw new Exception($"shortfall {seed} {assets} {size} {order} {day}");
            OffBonus=owned.Contains('O') || owned.Contains('R')?20:0;
            ManualFloor Play(int seats,bool post)
            {
                var f=new ManualFloor(choice.Schedule.Shifts.Keys,p.Guests,Start,book.NextSeed,seats,
                    capacity:choice.Costs.Capacity+(owned.Contains('Q')?1:0),patience:owned.Contains('C')?5:4,
                    schedule:p.Times.ToArray(),interactions:Types,affinity:Match);
                f.SetOpening(m,5);
                f.SetSchedule(choice.Schedule);
                if(post) book.Open(f,next=='W');
                if(!f.ChangeMode(f.Revision,ServiceMode.Automatic)) throw new Exception("mode");
                for(int step=0;!f.Finished && step<60;step++)
                    if(!f.Advance(f.Revision)) throw new Exception(f.Error);
                if(!f.Finished) throw new Exception("unfinished");
                return f;
            }
            bool seat=owned.Contains('S');
            var control=seat?Play(4,false):null;
            var actual=Play(seat?5:4,true);
            var result=book.Close(actual);
            spent+=extra;
            if(book.Balance-spent!=cash+result.Sales-result.Expenses-extra) throw new Exception("cash");
            int gain=seat?actual.Completed-control.Completed:0;
            bool saved=seat && gain>0 && actual.Visits.Any(v=>v.Seat==5) &&
                actual.Visits.Zip(control.Visits,(v,c)=>v.Status==VisitStatus.Completed &&
                    (c.Status==VisitStatus.Timeout || c.Status==VisitStatus.Full)).Any(x=>x);
            output.WriteLine($"{seed},{assets},{size},{PreferMatch},{order},{day},{next},{book.Balance-spent},{result.Sales},{result.Costs.Wages},{result.Expenses+extra},{actual.Completed},{result.Count(VisitStatus.Timeout)},{result.Count(VisitStatus.Full)},{result.Count(VisitStatus.Closing)},{(result.RecoveredBeforeOpening?1:0)},{gain},{(saved?1:0)},{(seat?actual.Sales-control.Sales:0)}");
        }
    }

    public static void Run(string root,bool busyOnly,bool combined)
    {
        targeted=busyOnly;
        using var output=new StreamWriter(Path.Combine(root,"days.csv"));
        output.WriteLine("seed,assets,size,match,order,day,buy,cash,sales,wages,cost,done,timeout,full,closing,recovery,gain,saved,delta");
        foreach(bool match in new[]{false,true})
        foreach(string assets in new[]{"Standard","Single","MatchOnly"})
        foreach(uint seed in new uint[]{1,42,99})
        foreach(int size in new[]{1,2,4,5})
        {
            PreferMatch=match;
            string[] orders=size switch
            {
                5=>new[]{"H","HW","HC","HWC","HWS","HS","HWQ","WH","WHC","CH","HCS","HSC","HR"},
                4=>new[]{"","W","C","WC","WS","S","WQ","R"},
                _=>new[]{"","W","C","WC","O","R"}
            };
            if(targeted) orders=size==5?new[]{"H","HW","HS","HWS","HC","HCS"}:Array.Empty<string>();
            if(combined) orders=size==5?new[]{"H","HW","HWC","HWCS","HWS","HWSC"}:Array.Empty<string>();
            foreach(string order in orders) Trial(output,seed,size,assets,order);
            output.Flush();
        }
    }
}

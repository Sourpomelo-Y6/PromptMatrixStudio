using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class GrowthTrials
{
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};

    static void Trial(StreamWriter output,uint seed,int size,string assets, string order,string policy,
        ServicePolicy selected)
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
        Reset(policy);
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
            ManualFloor Play(ArrivalPlan plan,OpeningConditions morning,StaffingAdvice roster)
            {

                var f=plan.Open(roster.Schedule.Shifts.Keys,Start,book.NextSeed,4,roster.Costs.Capacity,Types,Match,selected);
                f.SetOpening(morning,5);
                f.SetSchedule(roster.Schedule);
                book.Open(f,buy);
                if(!f.ChangeMode(f.Revision,ServiceMode.Automatic)) throw new Exception("mode");
                for(int step=0;!f.Finished && step<60;step++)
                    if(!f.Advance(f.Revision)) throw new Exception(f.Error);
                var visits=f.Visits;
                int Count(VisitStatus status)=>visits.Count(v=>v.Status==status);
                int lost=Count(VisitStatus.Timeout)+Count(VisitStatus.Full)+Count(VisitStatus.Closing);
                if(!f.Finished || f.Completed+lost!=plan.Guests.Count || visits.Count!=plan.Guests.Count)
                    throw new Exception("incomplete");
                return f;
            }
            var floor=Play(p,m,advice);
            var result=book.Close(floor);
            if(result.Policy!=selected || result.Expenses!=advice.Costs.Total || result.Sales!=floor.Sales)
                throw new Exception("posting");
            foreach(var pair in advice.Schedule.Shifts)
            {
                int i=Array.IndexOf(Staff,pair.Key);
                var shift=pair.Value.Kind;
                var visits=result.Visits.Where(v=>v.Employee==pair.Key).ToArray();
                int done=visits.Count(v=>v.Status==VisitStatus.Completed);
                int xp=shift==ShiftKind.Off ? 0 : (shift==ShiftKind.FullDay?8:5)+visits.Length+2*done;
                Grow(i,xp);
                if(day==7 || day==30 || day==100 || day==365)
                    people.WriteLine($"{seed},{selected},{policy}{(design?size.ToString():"")},{day},{i},{level[i,0]},{level[i,1]},{level[i,2]},{worked[i]},{capped[i]}");
            }
            output.WriteLine($"{seed},{selected},{policy}{(design?size.ToString():"")},{day},{floor.Completed},{floor.Sales-result.Expenses},{result.Visits.Sum(v=>v.Satisfaction??0)},{result.NextFatigue.Values.Sum()},{result.NextFatigue.Count},{floor.Visits.Where(v=>v.Status==VisitStatus.Completed).Sum(v=>v.OpenSeatSteps)},{boosts}");
            boosts=0;
        }
        if(index!=order.Length || book.Balance!=2500+book.TotalNet) throw new Exception("year");
    }

    static string mode;
    static bool design;
    static int[,] level;
    static int[] worked,capped,credit;
    static int[,] points;
    static int boosts;
    static StreamWriter people;
    static void Reset(string scenario)
    {
        mode=scenario;
        level=new int[5,3];
        points=new int[5,3];
        worked=new int[5]; capped=new int[5]; credit=new int[5];
        boosts=0;
    }

    // Levels are increments over 20. Keep fractional XP in ten-thousandths.
    static void Grow(int i,int xp)
    {
        if(xp==0) return;
        worked[i]++;
        if(xp>(mode=="Cap12"?12:20)) capped[i]++;
        if(mode=="None") return;
        int focus=Array.IndexOf(new[]{"Quality","Speed","Stamina"},mode=="HalfSpeed"?"Speed":mode);
        for(int a=0;a<3;a++)
        {
            int share=focus<0?(a==0?34:33):(a==focus?60:20);
            int bonus=mode=="Even"?100:i%4==3?108:i%4==a?125:100;
            points[i,a]+=Math.Min(xp,mode=="Unlimited"?1000:mode=="Cap12"?12:20)*share*bonus;
            while(level[i,a]<80)
            {
                int cost=10000*(10+(mode=="Linear"?0:level[i,a]));
                if(points[i,a]<cost) break;
                points[i,a]-=cost;
                level[i,a]++;
            }
        }
    }

    static int Gain(string id,int axis)
    {
        int only=Array.IndexOf(new[]{"OnlyQ","OnlyS","OnlyT"},mode=="HalfSpeed"?"Speed":mode);
        return only>=0 && only!=axis ? 0 : level[Array.IndexOf(Staff,id),axis];
    }
    internal static int Quality(string id,int score)=>Math.Min(100,score+Gain(id,0)/10);
    internal static int Fatigue(string id,EmployeeShift shift,int next)
    {
        if(next<=shift.Fatigue) return next;
        return next-Math.Min((next-shift.Fatigue)/4,Gain(id,2)/16);
    }
    internal static bool Fast(string id)
    {
        int i=Array.IndexOf(Staff,id);
        credit[i]+=Gain(id,1);
        int threshold=design || mode=="HalfSpeed" ? 800 : 400;
        if(credit[i]<threshold) return false;
        credit[i]-=threshold;
        boosts++;
        return true;
    }

    public static void Run(string root,bool stage15C=false)
    {
        design=stage15C;
        using var output=new StreamWriter(Path.Combine(root,"days.csv"));
        using var staff=new StreamWriter(Path.Combine(root,"staff.csv"));
        people=staff;
        output.WriteLine("seed,policy,mode,day,done,net,score,fatigue,n,steps,boosts");
        staff.WriteLine("seed,policy,mode,day,id,q,s,t,worked,capped");
        foreach(uint seed in new uint[]{1,42,99})
        foreach(ServicePolicy policy in Enum.GetValues(typeof(ServicePolicy)))
        foreach(string scenario in design ? new[]{"None","Talent","Quality","Speed","Stamina"} : new[]{"None","Even","Talent","Quality","Speed","Stamina","OnlyQ","OnlyS","OnlyT","Linear","Unlimited","HalfSpeed","Cap12"})
            foreach(int size in design ? new[]{2,5} : new[]{5})
            Trial(output,seed,size,"Standard",size==5?"HWSCR":"",scenario,policy);
    }
}

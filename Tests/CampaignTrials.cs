using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class CampaignTrials
{
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Small={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};
    // Priority first, ordinary preferences after it.
    static readonly string[] Likes={"abc","cde","eab","bcd"};
    static readonly string[] Traits={"ab","cd","ea","bc","de"};
    static int Stars(string s,string g,string[] Guests)
    {
        string t=Traits[Array.IndexOf(Staff,s)], p=Likes[Array.IndexOf(Guests,g)%Likes.Length];
        return (t.Contains(p[0])?2:0)+t.Intersect(p.Skip(1)).Count();
    }

    public static void Run(string root,int days,bool extended)
    {
        var cases=from seats in new[]{2,3,4,5} from wait in new[]{0,1}
                  from seed in new uint[]{1,42,99} from strategy in (extended?"ABbCcNDrdLEeFGJKTUHVWXIYZM":"ABCDEFGHI")
                  select (seats,wait,seed,strategy);
        System.Threading.Tasks.Parallel.ForEach(cases,new System.Threading.Tasks.ParallelOptions
            {MaxDegreeOfParallelism=4}, x=>Trial(root,days,x.seats,x.wait,x.seed,x.strategy,extended));
    }

    // Stage 17-C only. The Debug copy of StaffGrowth reads this on the trial worker.
    [ThreadStatic] public static int InitialLevel;

    public static void Design(string root,int days,bool overlap)
    {
        var options=overlap?new[]{"A0","V0","N300","N300v"}:new[]{"A0","V0","T300","U300","B200","B300","B400","N200","N300","N450",
            "r150","r250","r350","E400","E600","E800","B300v","N300v","r250v","E600v","U300v","T300v","E600w"};
        var cases=from level in new[]{20,60,90} from seats in new[]{2,3,4,5} from wait in new[]{0,1}
                  from seed in new uint[]{1,42,99} from option in options
                  select (level,seats,wait,seed,option);
        System.Threading.Tasks.Parallel.ForEach(cases,new System.Threading.Tasks.ParallelOptions
            {MaxDegreeOfParallelism=4}, x=>{
                InitialLevel=x.level;
                Trial(root,days,x.seats,x.wait,x.seed,x.option[0],true,x.option,overlap);
            });
    }

    static void Trial(string root,int days,int seats,int wait,uint seed,char strategy,bool extended,string option=null,bool overlap=false)
    {
        var Guests=extended?Enumerable.Range(1,32).Select(i=>"guest"+i).ToArray():Small;
        long spent=0;
        bool design=option!=null;
        bool festival=design && (option.EndsWith("v") || option.EndsWith("w"));
        int? priceOverride=design?int.Parse(option.Substring(1).TrimEnd('v','w')):(int?)null;
        string label=design?$"{InitialLevel}-{option}":(char.IsLower(strategy)?"alt":"")+strategy;
        using var file=new StreamWriter(Path.Combine(root,$"{seats}-{wait}-{seed}-{label}.csv"));
        file.WriteLine("seats,wait,seed,strategy,day,kind,extra,fee,profit,done,full,timeout,closing,requests,served,fatigue,levels,maxLoad,regularExtra,newExtra,away,blocked,rest,capped,trim,uniqueNew,balance");
        bool Match(string s,string g)=>Stars(s,g,Guests)>0;
        bool Available(string t,string a,string r)=>t=="A" || t=="B" ||
            (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct));
        NormalPlaySessionV3 Start(string s,string g,string i,uint n)
        {
            var play=new NormalPlaySessionV3(Types,i,Match(s,g),n,Available,
                (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","台詞","描写"));
            return play;
        }
        string[] Features(string value)=>value.Select(c=>c.ToString()).ToArray();
        var customers=new CustomerDay(
            Staff.ToDictionary(s=>s,s=>Features(Traits[Array.IndexOf(Staff,s)])),
            Guests.ToDictionary(g=>g,g=>Features(Likes[Array.IndexOf(Guests,g)%Likes.Length])));
        var book=new DailyLedger(Staff,Staff.Take(4),equipmentEnabled:true,trainingEnabled:true,customers:customers);
        var block=new ArrivalBlock(seed);
        var progress=new OpeningConditions.Progress();
        var seen=new HashSet<string>();
        var load=Staff.ToDictionary(s=>s,s=>0);
        int baseSeats=Math.Min(seats,4);
        for(int day=1;day<=days;day++)
        {
            if(day==block.FirstDay+10) block=block.Next();
            var m=progress.Next(book.History,book.Customers);
            var plan=block.Plan(m,Guests,book.History);
            var list=plan.Times.Zip(plan.Guests,(t,g)=>(t,g)).ToList();
            int natural=list.Count, fresh=0,regular=0,fee=0;
            var random=new Random((int)seed*10000+day);
            var buy=day switch {5 when wait==1=>Equipment.WaitingArea,
                15 when seats==5=>Equipment.FifthSeat,20=>Equipment.RestRoom,_=>Equipment.None};
            StaffingAdvice Advice(ArrivalKind k)=>StaffingAdvice.Create(book,StaffingPolicy.Forecast,
                baseSeats,k,Guests,m,buy,day==8?new[]{"staff5"}:null);
            var original=Advice(plan.Kind);
            int capacity=day<15?baseSeats:seats;
            int cap=option=="E600w"?7:strategy=='Y'?3:strategy=='Z'?7:5;
            int trim=0,blocked=0,rest=0;
            int Spare(bool early)=>Math.Min(capacity,early?original.EarlyCount:original.LateCount)*2
                -list.Count(v=>(v.t<8)==early);
            void Add(char target,int count,int price,Random rng,bool seasonal=false)
            {
                var pool=Guests.Where(g=>target=='C'?!seen.Contains(g):target!='D'||m.RegularSince(g).HasValue).ToArray();
                if(!seasonal && pool.Length==0 && (strategy=='N'||strategy=='r')) return;
                if(pool.Length==0) pool=Guests;
                if(design && list.Count==natural+cap) return;
                fee+=seasonal?price:(priceOverride??price);
                trim+=Math.Max(0,list.Count-natural+count-cap);
                for(int i=0;i<count && list.Count<natural+cap;i++)
                {
                    string g=pool[rng.Next(pool.Length)];
                    if(!seen.Contains(g)) fresh++;
                    if(m.RegularSince(g).HasValue) regular++;
                    int t=target=='W'?2+i*6:rng.Next(17);
                    if(!seasonal && "JTU".Contains(strategy))
                    {
                        bool early=Spare(true)>Spare(false);
                        t=Enumerable.Range(early?0:8,early?8:9)
                            .OrderBy(x=>list.Count(v=>Math.Abs(v.t-x)<3)).ThenBy(x=>x).First();
                    }
                    list.Add((t,g));
                }
            }
            char ad=strategy switch {
                'F' or 'J' or 'K' or 'T'=>plan.Kind==ArrivalKind.Quiet?'B':'A',
                'G' or 'I' or 'Y' or 'Z'=>natural<2*(day<15?baseSeats:seats)?'B':'A',
                'U'=>Math.Max(Spare(true),Spare(false))>=2?'B':'A',
                'N'=>'C','L' or 'r'=>'D',
                _=>char.ToUpperInvariant(strategy)};
            int scale=char.IsLower(strategy) && strategy!='r'?2:1;
            switch(ad)
            {
                case 'B':Add(ad,random.Next(1,3),300/scale,random);break;
                case 'C':Add(ad,random.Next(2,4),600/scale,random);break;
                case 'D':Add(ad,random.Next(1,3),500/scale,random);break;
                case 'E':Add(ad,random.Next(3,6),1000/scale,random);break;
            }
            int period=strategy=='W'?20:strategy=='X'?31:30;
            // Stress an early spring event while the 32-person roster still has new guests.
            bool eventDay=overlap ? day>=2 && day<=4 : (day-1)%period>=period-3;
            if((festival || "HVWXIYZ".Contains(strategy)) && eventDay)
            {
                char season="CBDW"[(day-1)/period%4];
                Add(season,season=='B'?4:3,festival || strategy=='V'?300:600,new Random((int)seed*10000+day+2000000),true);
            }
            var roster=list.Count>=10?Advice(ArrivalKind.Busy):original;
            var schedule=roster.Schedule;
            var spare=schedule.Shifts.FirstOrDefault(p=>p.Value.Kind==ShiftKind.Off && p.Value.Fatigue<100).Key;
            if(spare!=null && plan.Kind==ArrivalKind.Quiet && "KTM".Contains(strategy))
                schedule=roster.Edit(new Dictionary<string,ShiftKind>{{spare,ShiftKind.FullDay}});
            if(spare!=null && strategy=='L' && day>=101 && day<=160)
            {
                var popular=schedule.Shifts.Keys.Where(s=>schedule.Shifts[s].Kind!=ShiftKind.Off && roster.Regulars[s]>0)
                    .OrderByDescending(s=>roster.Regulars[s]).FirstOrDefault();
                if(popular!=null)
                {
                    schedule=roster.Edit(new Dictionary<string,ShiftKind>{{popular,ShiftKind.Off},{spare,schedule.Shifts[popular].Kind}});
                    rest=1;
                }
            }
            if(extended && fee>0 && book.Balance-spent<book.Quote(schedule,buy).Total+fee+1500)
            {
                blocked=1;
                fee=fresh=regular=trim=0;
                list.RemoveRange(natural,list.Count-natural);
                roster=original;
                schedule=original.Schedule;
            }
            spent+=fee;
            if(extended && book.Balance-spent<book.Quote(schedule,buy).Total) throw new Exception($"cash {seats} {seed} {strategy} {day}");
            int uniqueNew=list.Skip(natural).Select(v=>v.g).Distinct().Count(g=>!seen.Contains(g));
            var sorted=list.OrderBy(v=>v.t).ToArray();
            var f=new ManualFloor(roster.Schedule.Shifts.Keys,sorted.Select(v=>v.g),Start,book.NextSeed,
                baseSeats,capacity:roster.Costs.Capacity,schedule:sorted.Select(v=>v.t).ToArray(),
                interactions:Types,affinity:Match,policy:ServicePolicy.Standard);
            f.SetOpening(m,5);
            f.SetSchedule(schedule);
            book.Open(f,buy);
            if(!f.ChangeMode(f.Revision,ServiceMode.Automatic)) throw new Exception("mode");
            for(int step=0;!f.Finished && step<60;step++)
                if(!f.Advance(f.Revision)) throw new Exception(f.Error);
            if(!f.Finished) throw new Exception("unfinished");
            var r=book.Close(f);
            var done=r.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
            foreach(var v in done) load[v.Employee]++;
            seen.UnionWith(list.Select(v=>v.g));
            int Count(VisitStatus status)=>r.Visits.Count(v=>v.Status==status);
            int full=Count(VisitStatus.Full), timeout=Count(VisitStatus.Timeout), closing=Count(VisitStatus.Closing);
            if(done.Length+full+timeout+closing!=list.Count) throw new Exception("visit total");
            var requests=done.Where(v=>v.PreferredEmployee!=null).ToArray();
            int served=requests.Count(v=>v.Employee==v.PreferredEmployee);
            int away=requests.Count(v=>schedule.Shifts[v.PreferredEmployee].Kind==ShiftKind.Off);
            int levels=r.NextTraining.Values.Sum(t=>t.Service.Level+t.Speed.Level+t.Stamina.Level);
            int capped=r.NextTraining.Values.Sum(t=>new[]{t.Service,t.Speed,t.Stamina}.Count(a=>a.Level==100));
            file.WriteLine($"{seats},{wait},{seed},{strategy},{day},{plan.Kind},{list.Count-natural},{fee},{r.Sales-r.Expenses-fee},{done.Length},{full},{timeout},{closing},{requests.Length},{served},{r.NextFatigue.Values.Sum()},{levels},{load.Values.Max()},{regular},{fresh},{away},{blocked},{rest},{capped},{trim},{uniqueNew},{book.Balance-spent}");
        }
    }
}

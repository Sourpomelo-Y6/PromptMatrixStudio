using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class AffinityTrials
{
    static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Guests={"match","other","third","fourth"};
    static readonly string[] Types={"A","B","C","D"};
    // Priority first, ordinary preferences after it.
    static readonly string[] Likes={"abc","cde","eab","bcd"};
    static readonly string[] Traits={"ab","cd","ea","bc","de"};
    static string mode, scenario;
    static bool absent;
    public static bool Available(string id)=>!absent || id!="staff";
    static bool Spread=>mode=="Spread" || mode=="Stable" || mode=="Window" || mode=="Gap6";
    static int Gap=>mode=="Gap6"?6:mode=="Stable" || mode=="Window"?4:2;
    static int[] loads;
    static int Stars(string s,string g)
    {
        string t=Traits[Array.IndexOf(Staff,s)], p=Likes[Array.IndexOf(Guests,g)];
        if(scenario=="Empty") return 0;
        if(scenario=="Popular" || scenario=="Leave") p="abc";
        return (t.Contains(p[0])?2:0)+t.Intersect(p.Skip(1)).Count();
    }
    public static int Rank(string s,string g)=>mode=="Binary"?Math.Min(1,Stars(s,g)):Stars(s,g);
    public static int Load(string s)=>Spread?loads[Array.IndexOf(Staff,s)]:0;

    public static void Run(string root,bool design,bool integrated)
    {
        using var file=new StreamWriter(Path.Combine(root,"days.csv"));
        file.WriteLine((design?"scenario,awayPicks,":"")+"seed,policy,mode,day,done,lost,sales,profit,score,requests,served,changes,rookie,fatigue,staff,levels,maxLoad,alternativeScore,first");
        foreach(string testCase in design ? new[]{"Base","Popular","Late","Leave","Empty"} : new[]{""})
        foreach(uint seed in new uint[]{1,42,99})
        foreach(ServicePolicy policy in Enum.GetValues(typeof(ServicePolicy)))
        {
            scenario=testCase;
            var plans=new List<ArrivalPlan>();
            foreach(string test in integrated ? new[]{"Binary","Stable"} : design ? new[]{"Binary","Stable","Window","Gap6"} : new[]{"Binary","Rank","Tier","Recent","Blend","Spread","Stable"})
            {
                mode=test;
                Trial(file,seed,policy,plans,integrated && test=="Stable");
            }
        }
    }

    static void Trial(StreamWriter file,uint seed,ServicePolicy policy,List<ArrivalPlan> plans,bool integrated)
    {
        loads=new int[5];
        var previous=new Dictionary<string,string>();
        var days=new Dictionary<(string,string),List<int>>();
        foreach(var g in Guests) foreach(var s in Staff) days[(g,s)]=new List<int>();
        bool Match(string s,string g)=>Stars(s,g)>0;
        bool Available(string t,string a,string r)=>t=="A" || t=="B" ||
            (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct));
        NormalPlaySessionV3 Start(string s,string g,string i,uint n)
        {
            var play=new NormalPlaySessionV3(Types,i,Match(s,g),n,Available,
                (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","台詞","描写"));
            if(!integrated && mode!="Binary" && mode!="Rank")
                play.SetAffinity(Stars(s,g),new[]{0,3,5,8}[Stars(s,g)]);
            return play;
        }
        string[] Features(string value)=>value.Select(c=>c.ToString()).ToArray();
        var customers=integrated ? new CustomerDay(
            Staff.ToDictionary(s=>s,s=>Features(Traits[Array.IndexOf(Staff,s)])),
            Guests.ToDictionary(g=>g,g=>Features(scenario=="Empty"?"":scenario=="Leave" || scenario=="Popular"
                ?"abc":Likes[Array.IndexOf(Guests,g)]))) : null;
        var book=new DailyLedger(Staff,Staff.Take(4),equipmentEnabled:true,trainingEnabled:true,customers:customers);
        var block=new ArrivalBlock(seed);
        var progress=new OpeningConditions.Progress();
        var morning=new CustomerMorning();
        for(int day=1;day<=(scenario==""?1000:365);day++)
        {
            absent=scenario=="Leave" && day>=101 && day<=160;
            if(day==block.FirstDay+10) block=block.Next();
            var m=progress.Next(book.History,book.Customers);
            int changes=0,first=0;
            foreach(var g in Guests)
            {
                string pick=m.Preferred(g);
                if(pick==null) continue;
                previous.TryGetValue(g,out var old);
                if(mode=="Recent" || mode=="Blend" || Spread)
                {
                    int Value(string s)
                    {
                        var history=days[(g,s)];
                        int recent=history.Count(d=>d>=day-30);
                        return mode=="Recent"?recent:mode=="Window"?2*recent:Math.Min(10,history.Count)+2*recent;
                    }
                    string best=Staff.OrderByDescending(Value).ThenByDescending(s=>days[(g,s)].LastOrDefault())
                        .ThenBy(s=>s,StringComparer.Ordinal).First();
                    pick=old!=null && Value(best)-Value(old)<Gap?old:best;
                    if(!integrated) m.Pick(g,pick);
                    else if(m.Preferred(g)!=pick) throw new Exception("integrated preference");
                }
                if(old==null) first++;
                else if(old!=pick) changes++;
                previous[g]=pick;
            }
            if(mode=="Stable")
            {
                foreach(var g in Guests)
                {
                    if(morning.Preferred(g)!=m.Preferred(g) || morning.RegularSince(g)!=m.RegularSince(g))
                        throw new Exception($"preference {scenario} {seed} {policy} {day} {g}");
                    foreach(var s in Staff)
                    {
                        var record=morning.Record(g,s);
                        var history=days[(g,s)];
                        int recent=history.Count(d=>d>=day-30);
                        if(record.Days!=history.Count || record.Last!=history.LastOrDefault() ||
                            record.Recent!=recent || record.Score!=Math.Min(10,history.Count)+2*recent ||
                            morning.Completed(s)!=Load(s)) throw new Exception("history mismatch");
                    }
                }
            }
            if(mode=="Binary") plans.Add(block.Plan(m,Guests,book.History));
            var plan=plans[day-1];
            var buy=day switch {2=>Equipment.WaitingArea,10=>Equipment.Comfort,15 when scenario!="Late"=>Equipment.FifthSeat,
                102 when scenario=="Late"=>Equipment.FifthSeat,
                20=>Equipment.RestRoom,_=>Equipment.None};
            var roster=StaffingAdvice.Create(book,StaffingPolicy.Forecast,4,plan.Kind,Guests,m,buy,
                day==(scenario=="Late"?101:3)?new[]{"staff5"}:null);
            if(integrated)
                foreach(var s in roster.Schedule.Shifts.Keys)
                    if(roster.Regulars[s]!=Guests.Count(g=>morning.Preferred(g)==s))
                        throw new Exception("roster preference");
            if(absent && roster.Schedule.Shifts["staff"].Kind!=ShiftKind.Off) throw new Exception("leave");
            var f=plan.Open(roster.Schedule.Shifts.Keys,Start,book.NextSeed,4,roster.Costs.Capacity,Types,Match,policy);
            f.SetOpening(m,5);
            f.SetSchedule(roster.Schedule);
            book.Open(f,buy);
            if(!f.ChangeMode(f.Revision,ServiceMode.Automatic)) throw new Exception("mode");
            for(int step=0;!f.Finished && step<60;step++)
                if(!f.Advance(f.Revision)) throw new Exception(f.Error);
            if(!f.Finished) throw new Exception("unfinished");
            var r=book.Close(f);
            if(mode=="Stable") morning=integrated ? ((CustomerDay)book.Customers).Morning : morning.Next(r);
            if(integrated)
                foreach(var v in f.Visits.Where(v=>v.Status==VisitStatus.Completed))
                    if(v.Score.Affinity!=new[]{0,3,5,8}[Stars(v.Employee,v.Guest)])
                        throw new Exception("integrated affinity");
            var done=r.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
            if(r.Visits.Count!=plan.Guests.Count || done.Length!=f.Completed || r.Sales!=f.Sales)
                throw new Exception("ledger");
            foreach(var v in done)
            {
                if(v.PreferredEmployee!=m.Preferred(v.Guest)) throw new Exception("request");
                loads[Array.IndexOf(Staff,v.Employee)]++;
                var list=days[(v.Guest,v.Employee)];
                if(v.Satisfaction>=70 && list.LastOrDefault()!=day) list.Add(day);
            }
            var requests=done.Where(v=>v.PreferredEmployee!=null).ToArray();
            int served=requests.Count(v=>v.Employee==v.PreferredEmployee);
            int alt=requests.Where(v=>v.Employee!=v.PreferredEmployee).Sum(v=>v.Satisfaction.Value);
            int levels=r.NextTraining.Values.Sum(t=>t.Service.Level+t.Speed.Level+t.Stamina.Level);
            if(scenario!="") file.Write($"{scenario},{previous.Values.Count(id=>id=="staff")},");
            file.WriteLine($"{seed},{policy},{mode},{day},{done.Length},{plan.Guests.Count-done.Length},{r.Sales},{r.Sales-r.Expenses},{done.Sum(v=>v.Satisfaction.Value)},{requests.Length},{served},{changes},{(previous.ContainsValue("staff5")?1:0)},{r.NextFatigue.Values.Sum()},{r.NextFatigue.Count},{levels},{loads.Max()},{alt},{first}");
        }
    }
}

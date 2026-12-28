using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using PromptMatrixGame.Rules;

public sealed class BusinessPersonality
{
    [ThreadStatic] static BusinessPersonality current;
    internal static int Level => current.level;
    static readonly string[] Staff = {"staff","staff2","staff3","staff4","staff5"};
    static readonly string[] Modes = {"base","price","quality","fast","regular","train","ads","spread","quiet"};
    static readonly string[] Profiles = {"none","early","late","new","regular","proxy","mix","rotate"};
    readonly Dictionary<string,int> seen = new Dictionary<string,int>();
    readonly int[] requests = new int[5], served = new int[5], stars = new int[4], fires = new int[6];
    readonly int[] actions = new int[4], changes = new int[4];
    readonly int level, profile;
    CustomerMorning today;
    BusinessPersonality(int l,int p) { level=l; profile=p; }

#if STAGE19I
    static readonly string[] Skills={"none","start","focus","welcome","comfort","backup"};

    void Configure(DailyLedger book,ManualFloor floor)
    {
        floor.Profiles=new PersonalityRoster(Staff.Select((id,i)=>
        {
            int p=profile<6?profile:1+(i+(profile==7?2:0))%5;
            return (id,"standard",p==1?"early":p==2?"late":"standard",Skills[p]);
        }));
        floor.UsesPersonality=true;
    }

    void Count(DailyLedger book,ManualFloor floor)
    {
        foreach(var visit in floor.Visits.Where(v=>v.Status==VisitStatus.Completed))
        {
            stars[floor.CustomerSeating.Affinity(visit.Employee,visit.Guest).Stars]++;
            foreach(var entry in visit.History.Where(e=>e.Action!=null))
            {
                var t=entry.Action;
                int i=t.ActionId==NormalPlayRulesV2.Direct?0:t.ActionId==NormalPlayRulesV2.Match?1:t.ActionId==NormalPlayRulesV2.Intense?2:3;
                actions[i]++;
                var effect=entry.Personality;
                if(effect==null) continue;
                if(effect.ActivatedSkill!=null) fires[Array.IndexOf(Skills,effect.ActivatedSkill)]++;
                if(NormalPlayRulesV2.SelectReaction(effect.Original,t.Roll)!=t.ReactionId) changes[i]++;
            }
        }
    }
#else
    internal static int Assign(string employee,string guest,int affinity,int priorToday)
    {
        var c=current;

        int p=c.profile;
        if(p>=6) p=1+(Array.IndexOf(Staff,employee)+(p==7?2:0))%5;
        string pick=c.today.Preferred(guest);
        c.seen.TryGetValue(guest,out int priorDays);
#if STAGE19C
        const int limit = 3;
#else
        const int limit = 1;
#endif
        if((p==3 && priorDays + priorToday >= limit) || (p==4 && !c.today.RegularSince(guest).HasValue)
            || (p==5 && (pick==null || pick==employee))) p=0;
        return p + 10*affinity;
    }

    internal static int ForAction(int code, List<NormalPlayTurnV2> history)
    {
#if STAGE19C
        // Switches do not consume a chance. Keep affinity for the first action count.
        if(code%10==3 && history.Count!=1) return code-3;
        if(code%10==4)
        {
            int first=history.FindIndex(t=>t.ReactionId=="confused" || t.ReactionId=="refuse");
            if(first<0 || first!=history.Count-1) return code-4;
        }
#endif
        return code;
    }

    internal static IReadOnlyList<int> Adjust(IReadOnlyList<int> weights,NormalPlayStateV2 s,string action,int p)
    {
        if(s.Turns==0) current.stars[p/10]++;
        p%=10;
        int i=Array.IndexOf(new[]{NormalPlayRulesV2.Direct,NormalPlayRulesV2.Match,NormalPlayRulesV2.Intense},action);
        current.actions[i<0?3:i]++;
        if(p==0) return weights;
#if STAGE19C
        int delta=p==1?(s.Turns<5?1:-1):p==2 && s.Turns>=5?3:0;
        bool fire=p==4 || p==3
            || s.Turns==(p==2?5:0);
        if(fire)
        {
            current.fires[p]++;
            delta+=p switch {1=>3,2=>5,5=>6,_=>8};
        }
#else
        int delta=p==1?(s.Turns<5?4:-4):p==2 && s.Turns>=5?4:0;
        if(s.Turns==(p==2?5:0)) { current.fires[p]++; delta+=8; }
#endif
        if(delta==0 || weights[0]==0 || weights[1]==0) return weights;
        var w=weights.ToArray();
        int from=delta>0?0:1, to=1-from;
        int shift=Math.Min(Math.Abs(delta),Math.Min(w[from]-1,100-w[to]));
        w[from]-=shift;
        w[to]+=shift;
        int roll=(int)(((ulong)unchecked(1664525u*s.Seed+1013904223u)*(uint)w.Sum())>>32);
        if(NormalPlayRulesV2.SelectReaction(w,roll)!=NormalPlayRulesV2.SelectReaction(weights,roll))
            current.changes[i<0?3:i]++;
        return w;
    }

#endif
    string Trial(int guests,int size,uint seed,string mode,int days)
    {
        current=this;
        using var sink=new StreamWriter(Stream.Null);
        var history=new GoalHistory(guests);
        var kinds=(GoalKind[])Enum.GetValues(typeof(GoalKind));
        var eligible=new bool[31,kinds.Length];
        var durations=new[]{7,30};
        var goals=new int[2,kinds.Length,2];
        DailyResult previous=null;
        int net=0,visits=0,done=0,sat=0,wait=0,met=0,levels=0;
        void Morning(DailyLedger book)
        {
            today=((CustomerDay)book.Customers).Morning;
            var session=book.Goals??book.EnableGoals();
            foreach(int n in durations)
                if(history.Day%n==0)
                    foreach(var k in kinds) eligible[n,(int)k]=session.CanStart(k,n);
        }
        void Observe(DailyResult r,CustomerMorning next)
        {
            net=checked(net+(int)r.Net);
            visits+=r.Visits.Count;
            levels=r.NextTraining.Values.Sum(t=>t.Service.Level+t.Speed.Level+t.Stamina.Level);
            foreach(var v in r.Visits)
            {
                seen.TryGetValue(v.Guest,out int previousVisits);
                seen[v.Guest]=previousVisits+1;
                if(v.Status!=VisitStatus.Completed) continue;
                done++; sat+=v.Satisfaction.Value; wait+=v.SeatedAt.Value-v.Arrival;
                served[Array.IndexOf(Staff,v.Employee)]++;
                if(v.PreferredEmployee==null) continue;
                requests[Array.IndexOf(Staff,v.PreferredEmployee)]++;
                if(v.Employee==v.PreferredEmployee) met++;
            }
            history.Append(new GoalDay(r,previous,next));
            previous=r;
            foreach(int n in durations)
            {
                if(history.Day%n!=0) continue;
                var period=history.Last(n);
                foreach(var k in kinds)
                {
                    if(!eligible[n,(int)k]) continue;
                    int j=n==7?0:1;
                    goals[j,(int)k,1]++;
                    if(period.Judge(k,n)==GoalStatus.Achieved) goals[j,(int)k,0]++;
                }
            }
        }
        GoalTrials.Trial(sink,Enumerable.Range(1,guests).Select(i=>"guest"+i).ToArray(),size,seed,mode,days,Observe,Morning
#if STAGE19I
            ,Configure,Count
#endif
        );
        if(history.Day!=days || served.Sum()!=done || requests.Sum()<met) throw new InvalidOperationException();
        var row=new[]{net,visits,done,sat,wait,met,levels}.Concat(requests).Concat(served).Concat(stars)
            .Concat(fires.Skip(1)).Concat(actions).Concat(changes).Concat(goals.Cast<int>());
        return $"{guests},{size},{seed},{mode},{level},{Profiles[profile]},{days},"+string.Join(",",row);
    }
    public static void Run(string root,string scope)
    {
        var jobs=(from g in new[]{4,32} from s in new[]{2,3,4,5} from seed in new uint[]{1,42,99}
            from m in Modes from l in new[]{20,60,100} from p in Enumerable.Range(0,Profiles.Length)
            where scope=="smoke" ? g==32 && s==5 && seed==42 && m=="base" :
                scope=="long" ? g==32 && s==5
#if !STAGE19I
                && seed==42
#endif
                && l==20 && (m=="base" || m=="regular") :
                l==20 || (g==32 && (s==2 || s==5) && seed==42)
            select (g,s,seed,m,l,p)).ToArray();
#if STAGE19I
        if(scope=="review")
        {
            // Match each flagged case against an unmodified team on independent seeds.
            var flags=File.ReadAllLines(Path.Combine(root,"cases.csv")).Select(s=>s.Split(',')).ToArray();
            jobs=(from a in flags from seed in Enumerable.Range(100,12)
                from p in new[]{0,Array.IndexOf(Profiles,a[0])}
                select (g:int.Parse(a[1]),s:int.Parse(a[2]),seed:(uint)seed,m:a[3],l:20,p)).Distinct().ToArray();
        }
#endif
        var lines=new string[jobs.Length];
        Parallel.For(0,jobs.Length,new ParallelOptions{MaxDegreeOfParallelism=8},i=>{
            var j=jobs[i];
            lines[i]=new BusinessPersonality(j.l,j.p).Trial(j.g,j.s,j.seed,j.m,scope=="long"?1000:(scope=="wide" || scope=="review")?365:30);
        });
        var header="guests,seats,seed,mode,level,profile,days,net,visits,done,sat,wait,met,levels,r1,r2,r3,r4,r5,s1,s2,s3,s4,s5,star0,star1,star2,star3,fEarly,fLate,fNew,fRegular,fProxy,direct,match,intense,other,cDirect,cMatch,cIntense,cOther";
        foreach(int n in new[]{7,30}) foreach(var k in Enum.GetNames(typeof(GoalKind))) header+=$",{k}{n},{k}{n}Eligible";
        File.WriteAllLines(Path.Combine(root,"business.csv"),new[]{header}.Concat(lines));
    }
}

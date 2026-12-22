using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class ShiftStudy
{
    private static readonly string[] Types={"A","B","C","D"};
    private static readonly string[] Staff={"staff","staff2","staff3","staff4","staff5"};
    private static readonly string[] Guests={"match","other","third","fourth"};
    private static bool Match(string s,string g)=>g=="match" || s=="staff2";
    private static NormalPlaySessionV3 Start(string s,string g,string i,uint n)=>
        new NormalPlaySessionV3(Types,i,Match(s,g),n,
            (t,a,r)=>t=="A" || t=="B" || (t=="C" && (a==NormalPlayRulesV2.Match || a==NormalPlayRulesV2.Direct)),
            (a,b,c,d)=>new NormalPlayAsset($"{a}-{b}-{c}-{d%3+1}","mock.png","台詞","描写"));

    // Single-threaded test hooks, installed in temporary sources only.
    static int[] fatigue, shift;
    static readonly int[] Pay={0,200,100,130};
    static readonly int[] Load={0,15,7,10};
    internal static bool Active(string id,int time)
    {
        int s=shift[Array.IndexOf(Staff,id)];
        return s==1 || s==(time<8?2:3);
    }
    internal static int Adjust(string id,int score)
    {
        int x=fatigue[Array.IndexOf(Staff,id)];
        return Math.Max(0,score-(x>=80?8:x>=60?3:0));
    }

    static void Schedule(string policy,ArrivalKind kind,int[] experience)
    {
        shift=new int[fatigue.Length];
        var pool=Enumerable.Range(0,shift.Length).Where(i=>fatigue[i]<100);
        if(policy=="Train") pool=pool.OrderBy(i=>experience[i]).ThenBy(i=>fatigue[i]);
        else if(policy!="All" && policy!="Base") pool=pool.OrderBy(i=>fatigue[i]);
        var ids=pool.ToArray();
        int count=policy=="Min"?2:policy=="Train"?3:4;
        bool forecast=policy=="Forecast" || policy=="Hire" || policy=="FullDay";
        if(forecast && kind==ArrivalKind.Quiet) count=2;
        for(int k=0;k<Math.Min(count,ids.Length);k++)
        {
            int i=ids[k];
            if((policy=="Rest" || forecast) && k>=2 && fatigue[i]>=60) break;
            shift[i]=policy=="FullDay"?1:forecast && k==3 && kind==ArrivalKind.Early?2:
                     forecast && k==3 && kind==ArrivalKind.Late?3:1;
        }
    }

    static void Play(StreamWriter log,uint seed,string policy,int days,List<ArrivalPlan> plans,bool live,int recovery=40,int size=4)
    {
        bool legacy=policy=="Base", hire=policy=="Hire";
        int n=hire?5:size;
        fatigue=new int[n];
        int[] exp=new int[n];
        var book=new DailyLedger();
        var block=new ArrivalBlock(seed);
        long net=0,wages=0;
        int visits=0,done=0,timeouts=0,score=0,requests=0,met=0,caps=0,closed=0,shortage=0,high=0,ot=0;
        for(int d=1;d<=days;d++)
        {
            if(d==block.FirstDay+10) block=block.Next();
            var morning=new OpeningConditions(new ServiceRecords(book.History,d-1));
            var p=legacy || live?block.Plan(morning,Guests,book.History,true):plans[d-1];
            if(legacy) plans.Add(p);
            Schedule(policy,p.Kind,exp);
            if(shift.All(x=>x==0)) closed++;
            int cost=legacy?0:30*n+shift.Sum(x=>Pay[x])+(hire && d==1?1000:0);
            if(2500+net<cost+300) shortage++;
            var floor=p.Open(Staff.Take(n),Start,book.NextSeed,4,2,Types,Match);
            floor.SetOpening(morning,4);
            book.Open(floor);
            if(!floor.ChangeMode(floor.Revision,ServiceMode.Automatic)) throw new Exception("mode");
            int[] extra=new int[n];
            for(int t=0;t<60 && !floor.Finished;t++)
            {
                int clock=floor.Time;
                if(!floor.Advance(floor.Revision)) throw new Exception(floor.Error);
                foreach(var v in floor.Visits.Where(v=>v.Status==VisitStatus.Seated))
                {
                    int i=Array.IndexOf(Staff,v.Employee);
                    if(shift[i]==2 && clock>=7) extra[i]++;
                }
            }
            var result=book.Close(floor);
            if(!floor.Visits.Select(v=>v.Guest).SequenceEqual(p.Guests) ||
               !floor.Visits.Select(v=>v.Arrival).SequenceEqual(p.Times) ||
               floor.Visits.Any(v=>v.SeatedAt.HasValue && !Active(v.Employee,v.SeatedAt.Value)))
                throw new Exception("plan or shift");
            net+=result.Net-cost;
            wages+=cost;
            visits+=result.Visits.Count;
            timeouts+=result.Count(VisitStatus.Timeout);
            var before=(int[])exp.Clone();
            foreach(var v in result.Visits.Where(v=>v.Status==VisitStatus.Completed))
            {
                done++;
                score+=v.Satisfaction.Value;
                exp[Array.IndexOf(Staff,v.Employee)]++;
                if(v.PreferredEmployee!=null) { requests++; if(v.Employee==v.PreferredEmployee) met++; }
            }
            for(int i=0;i<n && !legacy;i++)
            {
                if(fatigue[i]>=60 && shift[i]>0) high++;
                ot+=extra[i];
                int delta=shift[i]==0?-recovery:Load[shift[i]]-8+4*(exp[i]-before[i])+extra[i];
                fatigue[i]=Math.Clamp(fatigue[i]+delta,0,100);
                if(fatigue[i]==100) caps++;
            }
            if(d==30 || d==90 || d==365)
            {
                if(net!=book.TotalNet-wages || done!=exp.Sum()) throw new Exception("ledger");
                var next=new OpeningConditions(new ServiceRecords(book.History,d));
                int regular=Guests.Count(g=>next.Preferred(g)!=null);
                log.WriteLine($"{seed},{live},{policy},{n},{recovery},{d},{visits},{done},{timeouts},{score},{requests},{met},{regular},{net},{wages},{caps},{high},{closed},{shortage},{ot},{exp.Max()-exp.Min()}");
            }
        }
    }

    public static void Run(string root)
    {
        using var log=new StreamWriter(Path.Combine(root,"study.csv"));
        log.WriteLine("Seed,Live,Policy,N,Recovery,Days,Visits,Done,Timeout,Score,Requests,Met,Regular,Net,Cost,Caps,High,Closed,Shortage,Overtime,Gap");
        for(uint seed=1;seed<=10;seed++)
        {
            int days=seed<=3?365:30;
            var plans=new List<ArrivalPlan>();
            Play(log,seed,"Base",days,plans,false);
            foreach(string name in new[]{"All","Min","Rest","Forecast","Hire","Train"})
            {
                Play(log,seed,name,days,plans,false);
                Play(log,seed,name,30,plans,true);
            }
            foreach(string name in new[]{"Forecast","Hire","All","FullDay"})
                Play(log,seed,name,days,plans,false,50);
            Play(log,seed,"Forecast",30,plans,false,30);
            foreach(int n in new[]{1,2}) Play(log,seed,"All",30,plans,false,40,n);
            log.Flush();
            Console.WriteLine(seed);
        }
    }
}

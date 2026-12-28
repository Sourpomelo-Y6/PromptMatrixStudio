using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PromptMatrixGame.Rules;

public static class Stage19J
{
    [ThreadStatic] public static int Comfort;
    [ThreadStatic] public static int Margin;

    public static int Required(System.Collections.Generic.IEnumerable<string> picks,string current,string candidate)
    {
        if(Margin!=0) return Margin;
        int count=picks.Count(id=>id==current);
        return count*10>3*picks.Count() && count>picks.Count(id=>id==candidate)+1 ? 2 : 4;
    }

    public static void Run(string root)
    {
#if STAGE19K
        var jobs=(from count in new[]{4,32} from seats in new[]{2,3,4,5}
                  from seed in new[]{1,42,99}
                  from mode in new[]{"base","price","quality","fast","regular","train","ads","spread","quiet"}
                  from days in new[]{365,1000}
                  where days==365 || (count==32 && seats==5 && (mode=="base" || mode=="regular"))
                  from team in new[]{"mix","rotate","regular"}
                  from variant in new[]{"none","current","spread","noneSpread"}
                  where team=="mix" || !variant.StartsWith("none")
                  select (team,seed,variant,count,seats,mode,days)).ToArray();
#else
        var jobs=(from team in new[]{"regular","mix","rotate"}
                  from seed in new[]{1,42,99}.Concat(Enumerable.Range(100,12)).Concat(Enumerable.Range(200,30))
                  from variant in new[]{"none","style","skill","current","comfort4","none2","margin2","spread","noneSpread"}
                  where seed<200 || variant=="none" || variant=="current" || variant=="spread" || variant=="noneSpread"
                  select (team,seed,variant)).ToArray();
#endif
        var rows=new string[jobs.Length];
        Parallel.For(0,jobs.Length,new ParallelOptions{MaxDegreeOfParallelism=6},i=>{
#if STAGE19K
            var (team,seed,variant,count,seats,mode,days)=jobs[i];
#else
            var (team,seed,variant)=jobs[i];
            int count=team=="rotate"?32:4,seats=team=="rotate"?3:2,days=365;
            string mode=team=="rotate"?"regular":"fast";
#endif
            Comfort=variant=="comfort4"?4:8;
            Margin=variant.ToLowerInvariant().EndsWith("spread")?0:variant.EndsWith("2")?2:4;
            bool rotate=team=="rotate";
            var guests=Enumerable.Range(1,count).Select(n=>"guest"+n).ToArray();
            var ids=Enumerable.Range(1,5).Select(n=>n==1?"staff":"staff"+n).ToArray();
            var skills=new[]{"start","focus","welcome","comfort","backup"};
            var roster=new PersonalityRoster(ids.Select((id,k)=>{
                int j=team=="regular"?3:(k+(rotate?2:0))%5;
                bool none=variant.StartsWith("none");
                return (id,"standard",none || variant=="skill"?"standard":j==0?"early":j==1?"late":"standard",
                    none || variant=="style"?"none":skills[j]);
            }));
            using var sink=new StreamWriter(Stream.Null);
            int[] picks=new int[5], served=new int[5];
            int changes=0,held=0,met=0,score=0,satisfied=0,net=0;
            CustomerMorning morning=null;
            void Observe(DailyResult d,CustomerMorning next)
            {
                net+=(int)d.Net;
                foreach(var v in d.Visits.Where(v=>v.Status==VisitStatus.Completed))
                {
                    served[Array.IndexOf(ids,v.Employee)]++;
                    score+=v.Satisfaction.Value;
                    if(v.Satisfaction.Value>=70) satisfied++;
                    if(v.PreferredEmployee==null) continue;
                    picks[Array.IndexOf(ids,v.PreferredEmployee)]++;
                    if(v.Employee==v.PreferredEmployee) met++;
                }
                foreach(var g in guests)
                {
                    string old=morning.Preferred(g);
                    if(old==null) continue;
                    if(old!=next.Preferred(g)) changes++;
                    else if(ids.Max(id=>next.Record(g,id).Score)>next.Record(g,old).Score) held++;
                }
            }
            GoalTrials.Trial(sink,guests,seats,(uint)seed,mode,days,Observe,
                book=>{morning=((CustomerDay)book.Customers).Morning;var goals=book.Goals??book.EnableGoals();},
                (book,f)=>{f.UsesPersonality=true;f.Profiles=roster;});
            rows[i]=$"{team},{seed},{variant},{picks.Sum()},{picks.Max()},{met},{served.Sum()},{served.Max()},{score},{satisfied},{net},{changes},{held}";
#if STAGE19K
            rows[i]+=$",{count},{seats},{mode},{days}";
#endif
        });
        File.WriteAllLines(Path.Combine(root,"results.csv"),new[]{"team,seed,variant,requests,top,met,done,busiest,score,satisfied,net,changes,held"
#if STAGE19K
            +",guests,seats,mode,days"
#endif
        }.Concat(rows));
    }
}

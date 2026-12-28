using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class GoalStrategyChecks
{
    public static string Run19(string root,string variant)
    {
        var skills=new[]{"start","focus","welcome","comfort","backup"};
        bool neutral=variant=="neutral";
        return Run(root,new PersonalityRoster(Enumerable.Range(0,5).Select(i=>
        {
            int j=variant=="rotate"?(i+1)%skills.Length:i;
            return (i==0?"staff":"staff"+(i+1),"standard",neutral || j==4?"standard":j%2==0?"early":"late",
                neutral?"none":skills[j]);
        })));
    }

    public static string Run(string root) => Run(root,null);

    internal static string Run(string root,PersonalityRoster profiles)
    {
        using var sink = profiles==null ? new StreamWriter(Stream.Null) : new StreamWriter(Path.Combine(root,"days.csv"));
        if(profiles!=null) sink.WriteLine("guests,size,seed,mode,day,seats,net,visits,done,sat,wait,regular,requests,met,uniqueNew,levels,grown,ads,events,season,active,top,team");
        using var shares=profiles==null?null:new StreamWriter(Path.Combine(root,"staff.csv"));
        shares?.WriteLine("guests,size,seed,mode,employee,skill,work,done,requests,activated,applied");
        using var output = new StreamWriter(Path.Combine(root,"windows.csv"));
        output.WriteLine("Guests,Seats,Seed,Mode,Day,Duration,Kind,Result");
        var kinds = (GoalKind[])Enum.GetValues(typeof(GoalKind));
        var durations = new[]{7,30};
        int trials = 0;
        foreach(int guests in new[]{4,32})
        foreach(int size in new[]{2,3,4,5})
        foreach(uint seed in new uint[]{1,42,99})
        foreach(string mode in new[]{"base","price","quality","fast","regular","train","ads","spread","quiet"})
        {
            var counts=new int[5,5];
            int Index(string id)=>id=="staff"?0:int.Parse(id.Substring(5))-1;
            var history = new GoalHistory(guests);
            var eligible = new bool[31,kinds.Length];
            DailyResult previous = null;
            void Morning(DailyLedger book)
            {
                var session = book.Goals ?? book.EnableGoals();
                foreach(int n in durations)
                    if(history.Day % n == 0)
                        foreach(var kind in kinds)
                            eligible[n,(int)kind] = session.CanStart(kind,n);
            }
            void Observe(DailyResult result,CustomerMorning next)
            {
                if(profiles!=null)
                {
                    foreach(var pair in result.Schedule.Shifts)
                        if(pair.Value.Kind!=ShiftKind.Off) counts[Index(pair.Key),0]++;
                    foreach(var v in result.Visits.Where(x=>x.Status==VisitStatus.Completed))
                    {
                        int i=Index(v.Employee);
                        counts[i,1]++;
                        if(v.PreferredEmployee!=null) counts[Index(v.PreferredEmployee),2]++;
                        if(v.Personality.Activated) counts[i,3]++;
                        if(v.Personality.Applied) counts[i,4]++;
                    }
                }
                history.Append(new GoalDay(result,previous,next));
                previous = result;
                foreach(int n in durations)
                {
                    if(history.Day % n != 0) continue;
                    var period = history.Last(n);
                    foreach(var kind in kinds)
                    {
                        var status = eligible[n,(int)kind] ? period.Judge(kind,n).ToString() : "Locked";
                        if(status=="Active") throw new InvalidOperationException("Unfinished window");
                        output.WriteLine($"{guests},{size},{seed},{mode},{history.Day},{n},{kind},{status}");
                    }
                }
            }
            GoalTrials.Trial(sink,Enumerable.Range(1,guests).Select(i=>"guest"+i).ToArray(),
                size,seed,mode,365,Observe,Morning,(book,floor)=>{
                    if(profiles==null) return;
                    floor.Profiles=profiles;
                    floor.UsesPersonality=true;
                });
            if(history.Day!=365) throw new InvalidOperationException("Incomplete trial");
            if(profiles!=null)
                for(int i=0;i<5;i++)
                {
                    string id=i==0?"staff":"staff"+(i+1);
                    shares.WriteLine($"{guests},{size},{seed},{mode},{id},{profiles.For(id).Skill},"+
                        string.Join(",",Enumerable.Range(0,5).Select(k=>counts[i,k])));
                }
            trials++;
        }
        return $"PASS {trials} strategy trials";
    }
}

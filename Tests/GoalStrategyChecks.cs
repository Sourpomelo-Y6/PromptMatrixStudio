using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static class GoalStrategyChecks
{
    public static string Run(string root)
    {
        using var sink = new StreamWriter(Stream.Null);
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
                size,seed,mode,365,Observe,Morning);
            if(history.Day!=365) throw new InvalidOperationException("Incomplete trial");
            trials++;
        }
        return $"PASS {trials} strategy trials";
    }
}

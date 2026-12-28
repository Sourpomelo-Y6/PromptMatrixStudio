using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

public static class GoalSessionChecks
{
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Invalid operation accepted");
    }

    static void BoundaryChecks()
    {
        Reject(()=>new DailyLedger().EnableGoals());
        var staff = new[] {"a","b"};
        var roster = new CustomerDay(staff.ToDictionary(x=>x,x=>new[]{"a"}),
            new Dictionary<string,string[]> {{"guest",new[]{"a"}}});
        var book = new DailyLedger(staff,staff,equipmentEnabled:true,trainingEnabled:true,customers:roster);
        var session = book.EnableGoals();
        session.Start(GoalKind.Quality,7);
        session.Start(GoalKind.Team,30);
        for (int i=1;i<=7;i++)
            session.Settle(new GoalDay(i,visits:2,done:2,score:200,regular:0,requests:0,met:0));
        Check(session.Finished.Single().Status==GoalStatus.Insufficient &&
            session.Record(GoalKind.Quality,7,3).Wins==0 && session.Active(30).Progress.Days==7,"insufficient");
        GoalAttempt Attempt(GoalKind kind,int days,int done,int score) =>
            new GoalAttempt(1,kind,7,1,new GoalPeriod(Enumerable.Range(1,days)
                .Select(i=>new GoalDay(i,done:done,score:score))),GoalStatus.Achieved,days);
        Check(Attempt(GoalKind.Team,5,6,480).Beats(Attempt(GoalKind.Team,6,6,480)),"faster");
        Check(Attempt(GoalKind.Quality,7,6,481).Beats(Attempt(GoalKind.Quality,7,7,561)),"exact ratio");
        Check(!Attempt(GoalKind.Quality,7,6,480).Beats(Attempt(GoalKind.Quality,7,7,560)),"tie");
    }

    public static string Run(string root)
    {
        BoundaryChecks();
        var roster=new[]{"guest1","guest2","guest3","guest4"};
        DailyLedger ledger=null;
        ManualFloor current=null;
        GoalSession goals=null;
        var ids=new HashSet<long>();
        int retries=0, early=0;
        var seen=new HashSet<Badge>();

        void Morning(DailyLedger book)
        {
            ledger=book;
            int d=book.NextDay;
            if(d==1)
            {
                Check(book.Goals==null,"opt in");
                goals=book.EnableGoals();
                Reject(()=>book.EnableGoals());
                Reject(()=>goals.Start(GoalKind.Request,7));
                Reject(()=>goals.Start(GoalKind.Regular,30));
                Reject(()=>goals.SelectTitle(Badge.Open));
                var first=goals.Start(GoalKind.Volume,7);
                Check(first.Id==1 && first.StartDay==1 && first.Deadline==7,"first");
                Reject(()=>goals.Start(GoalKind.Team,7));
                var other=goals.Start(GoalKind.Volume,30);
                Check(other.Id==2 && other.Deadline==30,"parallel");
                Check(goals.Abandon(7,first.Id).Progress.Days==0,"abandon before first day");
                var next=goals.Start(GoalKind.Team,7);
                Reject(()=>goals.Abandon(7,first.Id));
                Check(next.Id==3 && next.Progress.Days==0,"same morning");
            }
            if(d==2)
            {
                goals.SelectTitle(Badge.Open);
                Check(goals.Title==Badge.Open,"title");
                goals.SelectTitle(null);
                var old=goals.Active(30);
                var stopped=goals.Abandon(30,old.Id);
                Check(stopped.Status==GoalStatus.Abandoned && stopped.EndDay==2 &&
                    stopped.Progress.Days==1 && old.Status==GoalStatus.Active,"immutable abandonment");
                var fresh=goals.Start(GoalKind.Volume,30);
                Check(fresh.Progress.Completed==0 && fresh.Deadline==31 && goals.Title==null,"restart");
            }
            if(d==15)
            {
                var active=goals.Active(30);
                Check(active.Preview(5).Volume==205 && active.Progress.MaxSeats==4,"expansion preview");
            }
            if(d==16) Check(goals.Active(30).Preview(2).Volume==205,"peak seats");
            if(d==32)
            {
                Check(goals.Active(30)==null && goals.Finished.Any(a=>a.StartDay==2 && a.EndDay==31 &&
                    a.Progress.MaxSeats==5 && a.Progress.Completed==book.History.Skip(1)
                    .Sum(r=>r.Count(VisitStatus.Completed))),"exact window");
            }
            if(d>31 && d<=38) return; // Keep trading with no new selections.
            foreach(int n in new[]{7,30})
            {
                if(goals.Active(n)!=null) continue;
                var k=(GoalKind)((d+n)%9);
                if(!goals.CanStart(k,n)) k=GoalKind.Black;
                goals.Start(k,n);
            }
        }

        void During(DailyLedger book, ManualFloor floor)
        {
            current=floor;
            Check(goals.Day==book.NextDay-1,"not settled");
            Reject(()=>goals.SelectTitle(null));
            Reject(()=>goals.Start(GoalKind.Team,7));
            if(goals.Active(30)!=null) Reject(()=>goals.Abandon(30,goals.Active(30).Id));
        }

        void BeforeClose(DailyLedger book,ManualFloor floor)
        {
            if(book.NextDay!=1 && book.NextDay!=5 && book.NextDay!=31 && book.NextDay!=365) return;
            var prior=goals.LastResults;
            int day=goals.Day, count=goals.Finished.Count, awards=goals.Unlocked.Count;
            try
            {
                book.Close(floor,r=>
                {
                    Reject(()=>goals.Start(GoalKind.Team,7));
                    throw new IOException("mock persistence failure");
                });
                throw new Exception("close succeeded");
            }
            catch(IOException)
            {
                Check(day==goals.Day && count==goals.Finished.Count && awards==goals.Unlocked.Count &&
                    prior==goals.LastResults && book.History.Count==day,"failed commit");
                retries++;
            }
        }

        void Observe(DailyResult result,CustomerMorning next)
        {
            int d=result.Day;
            var last=goals.LastResults;
            var badges=goals.LastAwards;
            Check(goals.Day==d && ledger.Close(current)==result && goals.LastResults==last &&
                goals.LastAwards==badges,"idempotent close");
            foreach(var badge in badges) Check(seen.Add(badge) && goals.Unlocked[badge]==d,"first award");
            if(d==38) Check(last.Count==0,"free play");
            foreach(var a in last)
            {
                Check(a.Progress.Days==d-a.StartDay+1 && a.Progress.Net==ledger.History.Skip(a.StartDay-1).Sum(r=>r.Net),
                    "progress");
                if(a.Status==GoalStatus.Active) continue;
                Check(a.EndDay==d && goals.Active(a.Duration)==null && ids.Add(a.Id),"finish");
                if(d<a.Deadline) early++;
            }
        }

        string path=Path.Combine(root,"integrated.csv");
        using(var output=new StreamWriter(path))
            GoalTrials.Trial(output,roster,5,42,"ads",1000,Observe,Morning,During,BeforeClose);
        Check(goals.Day==1000 && retries==4 && early>0 && seen.Count==goals.Unlocked.Count,"long run");
        Check(goals.Finished.Count==ids.Count+2 && goals.Finished.Any(a=>a.Status==GoalStatus.Missed),"history");
        foreach(var group in goals.Finished.Where(a=>a.Status==GoalStatus.Achieved)
            .GroupBy(a=>(a.Kind,a.Duration,a.Progress.MaxSeats)))
        {
            var record=goals.Record(group.Key.Kind,group.Key.Duration,group.Key.MaxSeats);
            Check(record.Wins==group.Count() && record.Best==group.Aggregate((a,b)=>b.Beats(a)?b:a),"best");
        }
        string baseline=Path.Combine(root,"baseline.csv");
        using(var output=new StreamWriter(baseline))
            GoalTrials.Trial(output,roster,5,42,"ads",1000,morningAction:b=>Check(b.Goals==null,"legacy"));
        Check(File.ReadLines(path).SequenceEqual(File.ReadLines(baseline)),"business unchanged");
        return $"PASS 1000 integrated vs disabled days; {goals.Finished.Count} finished including 2 abandoned, "+
            $"{early} early, {seen.Count} badges, {retries} retries";
    }
}

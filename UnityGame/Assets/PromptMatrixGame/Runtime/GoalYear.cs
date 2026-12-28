#if DEVELOPMENT_BUILD || UNITY_EDITOR || STAGE18I
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace PromptMatrixGame.Rules
{
    public static class GoalYearChecks
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidDataException(message);
        }

        static void Edit(BusinessSave b,int day)
        {
            Check(b.UsesGoals && b.Goals.Day==day-1,"morning");
            if(day==1 || day%91==0)
            {
                var current=b.Goals.Active(7);
                if(current==null) b.StartGoal(b.Generation,GoalKind.Black,7);
                b.AbandonGoal(b.Generation,7,b.Goals.Active(7).Id);
            }
            foreach(int n in new[]{7,30})
            {
                if(b.Goals.Active(n)!=null) continue;
                int index=b.Goals.Finished.Count(a=>a.Duration==n && a.Status!=GoalStatus.Abandoned);
                var kind=(GoalKind)((index+(n==7?4:0))%9);
                if(!b.CanStartGoal(kind,n)) kind=GoalKind.Team;
                b.StartGoal(b.Generation,kind,n);
            }
            if(day==2 || day%60==0)
                b.SaveTitle(b.Generation,b.Goals.Unlocked.OrderByDescending(p=>p.Value).ThenBy(p=>p.Key).First().Key);
            if(day%60==45) b.SaveTitle(b.Generation,null);
        }

        static string Attempt(GoalAttempt a)
        {
            if(a==null) return "-";
            var p=a.Progress;
            return $"{a.Id}:{a.Kind}:{a.Duration}:{a.StartDay}:{a.EndDay}:{a.Status}:{p.Days}:{p.MaxSeats}:"+
                $"{p.Net}:{p.Visits}:{p.Completed}:{p.Satisfaction}:{p.Wait}:{p.Regular}:{p.Requests}:{p.Met}:"+
                $"{p.TeamDays}:{p.BlackDays}:{p.Grown}";
        }

        static string Snapshot(BusinessSave b)
        {
            var g=b.Goals;
            var d=b.History.Last();
            var done=d.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
            var morning=((CustomerDay)b.Customers).Morning;
            var input=new GoalDay(d,d.Day==1?null:b.History[d.Day-2],morning);
            var scores=g.Current.Scores;
            string list(System.Collections.Generic.IEnumerable<string> values)=>string.Join(";",values);
            var best=g.Finished.Where(a=>a.Status==GoalStatus.Achieved).Select(a=>(a.Kind,a.Duration,a.Progress.MaxSeats))
                .Distinct().OrderBy(k=>k.Kind).ThenBy(k=>k.Duration).ThenBy(k=>k.MaxSeats)
                .Select(k=>g.Record(k.Kind,k.Duration,k.MaxSeats)).Select(r=>$"{r.Best.Id}:{r.Wins}");
            Check(g.Day==d.Day && g.LastResults.Count==2,"post");
            return string.Join(",",new object[]{d.Day,d.Seats,done.Sum(v=>v.Satisfaction.Value),
                done.Sum(v=>v.SeatedAt.Value-v.Arrival),done.Count(v=>morning.RegularSince(v.Guest)<d.Day),
                input.Requests,input.Met,done.Select(v=>v.Employee).Distinct().Count(),
                list(input.Grown.OrderBy(x=>x,StringComparer.Ordinal)),list(input.Served),
                scores.Quality,scores.Comfort,scores.Support,scores.Popularity,g.Title,
                list(g.Unlocked.OrderBy(v=>v.Key).Select(v=>$"{v.Key}:{v.Value}")),
                Attempt(g.Active(7)),Attempt(g.Active(30)),list(g.LastResults.Select(Attempt)),
                list(g.Finished.Select(Attempt)),list(best),list(g.LastAwards.Select(v=>v.ToString()))});
        }

        static void Analyze(BusinessAnalysis report)
        {
            var g=report.Goals;
            var all=g.Lifetime;
            Check(g.Records.Sum(r=>r.Wins)==all.Total.Achieved,"best");
            Check(g.Current.Basis.Days==30 && g.Current.Scores.Quality!=null,"scores");
            foreach(var period in new[]{report.Current,report.Previous}.Where(p=>p!=null))
            {
                var results=period.Goals;
                Check(results.Total.Judged==results.Short.Judged+results.Medium.Judged,"judged");
                foreach(var r in results.Reviews)
                    if(r.Operations!=null) Check(r.Operations.Net==r.Attempt.Progress.Net,"review net");
            }
        }

        internal static void Run19(string root,Func<string,string> resolve,bool restart,bool neutral,Action<BusinessSave,int> render=null)
        {
            var skills=new[]{"start","focus","welcome","comfort","backup"};
            var roster=new PersonalityRoster(skills.Select((skill,i)=>
                (i==0?"staff":"staff"+(i+1),"standard",neutral || i==4?"standard":i%2==0?"early":"late",neutral?"none":skill)));
            BusinessSave.VerifyStaffingYear(root,resolve,restart,render,true,true,true,true,true,true,Edit,Snapshot,Analyze,roster);
        }

        internal static void Run(string root,Func<string,string> resolve,bool restart,Action<BusinessSave,int> render=null) =>
            BusinessSave.VerifyStaffingYear(root,resolve,restart,render,true,true,true,true,true,true,Edit,Snapshot,Analyze);
#if STAGE18I
        public static void Check19(string root,bool neutral)=>Run19(root,PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,!neutral,neutral);
        public static void Daily(string root)=>Run(root,PromptMatrixStudio.Common.StudioStorage.ResolveDataFile,true);
#endif
    }
}
#endif

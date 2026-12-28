using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;

namespace PromptMatrixGame.Rules
{
    // Exact boundary fixtures only compiled into the Debug test assembly.
    internal sealed partial class GoalDay
    {
        internal GoalDay(int day, int seats = 3, int visits = 8, int done = 6, int score = 480,
            int wait = 6, int regular = 5, int requests = 5, int met = 2, long net = 2000,
            bool team = true, string[] grown = null, int ads = 0, CampaignSeason? season = null)
        {
            Day = day; Seats = seats; Visits = visits; Completed = done; Satisfaction = score;
            Wait = wait; Regular = regular; Net = net; Team = team;
            Preferred = Enumerable.Repeat("a", requests).ToArray();
            Served = Enumerable.Repeat("a", met).ToArray();
            Guests = new[] { "guest" };
            Grown = grown ?? Array.Empty<string>();
            Ads = ads; Festival = season;
        }
    }
}

public static class BusinessGoalChecks
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
    }

    static GoalPeriod Period(int days, Func<int,GoalDay> create) =>
        new GoalPeriod(Enumerable.Range(1,days).Select(create));

    static void Boundaries()
    {
        var example = Period(30,i => new GoalDay(i, done:i<=20?6:5, score:i<=20?420:350,
            wait:i<=15?9:8, requests:i<=10?4:3, met:i<=10?2:1));
        var s = example.Scores;
        Check(s.Quality==70 && s.Comfort==69 && s.Support==54 && s.Popularity==80,"design example");
        var none = new GoalHistory(4).Current.Scores;
        Check(none.Quality==null && none.Comfort==null && none.Support==null && none.Popularity==null,"empty");
        var zero = Period(7,i=>new GoalDay(i,visits:0,done:0,score:0,wait:0,regular:0,requests:0,met:0,team:false));
        Check(zero.Scores.Support==null && zero.Scores.Comfort==null &&
            zero.Judge(GoalKind.Request,7)==GoalStatus.Insufficient,"zero denominators");
        var low = Period(7,i=>new GoalDay(i,visits:i==1?3:4,done:i==1?2:3,score:160,
            regular:0,requests:i==1?0:1,met:0));
        foreach(var k in new[]{GoalKind.Regular,GoalKind.Request,GoalKind.Quality,GoalKind.Comfort})
            Check(low.Judge(k,7)==GoalStatus.Insufficient,k+" insufficient");
        Check(low.Scores.Support==null && low.Scores.Popularity==null && low.Scores.Comfort==null &&
            low.Scores.Quality==null,"low sample");
        var exact = Period(7,i=>new GoalDay(i,visits:4,done:3,score:240,regular:3,requests:1,met:1,wait:12));
        Check(exact.Scores.Support==100 && exact.Scores.Comfort==60 && exact.Scores.Quality==80,"minimum sample");
        var p = Period(7,i=>new GoalDay(i));
        foreach(GoalKind k in Enum.GetValues(typeof(GoalKind)))
            Check(p.Judge(k,7)==(k==GoalKind.Growth?GoalStatus.Missed:GoalStatus.Achieved),k.ToString());
        Check(p.TopEmployee=="a" && p.TopRequests==35,"request concentration");
        Check(Period(7,i=>new GoalDay(i,score:i==1?479:480)).Judge(GoalKind.Quality,7)==GoalStatus.Missed,"unrounded");
        Check(Period(7,i=>new GoalDay(i,met:i==1?1:2)).Judge(GoalKind.Request,7)==GoalStatus.Missed,"request below");
        Check(Period(7,i=>new GoalDay(i,net:i==1?0:2500)).Judge(GoalKind.Black,7)==GoalStatus.Missed,"zero net");
        Check(Period(7,i=>new GoalDay(i,seats:i==4?4:3)).Judge(GoalKind.Volume,7)==GoalStatus.Missed,"peak seats");
        Check(Period(5,i=>new GoalDay(i)).Judge(GoalKind.Team,7)==GoalStatus.Achieved &&
            Period(4,i=>new GoalDay(i)).Judge(GoalKind.Team,7)==GoalStatus.Active,"team early");
        Check(Period(6,i=>new GoalDay(i,net:9000)).Judge(GoalKind.Profit,7)==GoalStatus.Active,"profit waits");
        Check(Period(3,i=>new GoalDay(i,grown:new[]{"a"})).Judge(GoalKind.Growth,7)==GoalStatus.Active &&
            Period(2,i=>new GoalDay(i,grown:new[]{"a","b"})).Judge(GoalKind.Growth,7)==GoalStatus.Achieved,"unique growth");
        int[] volume={28,40,47,48,120,170,200,205}, profit={9000,14000,18000,18500,39000,62000,77000,78500};
        for(int j=0;j<8;j++)
        {
            int n=j<4?7:30;
            var t=new GoalTargets(n,2+j%4);
            Check(t.Volume==volume[j] && t.Profit==profit[j] && t.Comfort==new[]{52,75,87,90}[j%4],"table");
        }
    }

    static void History()
    {
        var h=new GoalHistory(1);
        var staff=StaffGrowth.Candidates(new[]{"a","b","c"}).Values.ToArray();
        Check(!h.CanStart(GoalKind.Regular,7,staff) && !h.CanStart(GoalKind.Request,7,staff) &&
            h.CanStart(GoalKind.Growth,30,staff) && !h.CanStart(GoalKind.Team,7,staff.Take(1).ToArray()),"options");
        bool multiple=false;
        for(int d=1;d<=1000;d++)
        {
            var old=staff[0];
            staff=staff.Select(a=>a.Settle(d,ShiftKind.FullDay,3,3)).ToArray();
            var a=staff[0];
            if((a.Service.Level>old.Service.Level?1:0)+(a.Speed.Level>old.Speed.Level?1:0)+
                (a.Stamina.Level>old.Stamina.Level?1:0)>=2)
            {
                multiple=true;
                Check(GoalDay.Improved(old,a),"simultaneous growth");
            }
            var day=new GoalDay(d,seats:d<=30?3:5,done:d<=30?6:8,score:d<=30?480:640,ads:2,
                grown:new[]{"a","b","c"},season:new CampaignCalendar(d).Active?new CampaignCalendar(d).Season:(CampaignSeason?)null);
            var earned=h.Append(day);
            Check(h.Append(day).Count==0,"duplicate");
            if(d==1) Check(earned.Count==3 && h.NewGuests()==1,"simultaneous awards");
            if(d==7) Check(h.CanStart(GoalKind.Request,7,staff),"request eligible");
            if(d==59) Check(h.Previous==null && !h.Unlocked.ContainsKey(Badge.Large),"mixed seats");
            if(d==60) Check(h.Previous.Completed==180 && h.Current.Completed==240 && h.NewGuests(true)==1,"previous");
        }
        Check(multiple && !h.CanStart(GoalKind.Growth,7,staff) && h.CanStart(GoalKind.Team,7,staff),"cap");
        Check(h.Unlocked.Count==11 && h.Unlocked[Badge.Small]==30 && h.Unlocked[Badge.Large]==60 &&
            h.Unlocked[Badge.Favorite]==50 && h.Unlocked[Badge.Flyer]==50 && h.Unlocked[Badge.Year]==365 &&
            h.Unlocked[Badge.Steady]==30 && h.Unlocked[Badge.Seasons]==118 && h.Unlocked[Badge.Thousand]==133 &&
            h.NewGuests()==0,"first unlock dates");
        try { h.Append(new GoalDay(1002)); throw new Exception("gap accepted"); }
        catch(InvalidOperationException) { Check(h.Day==1000,"gap"); }
    }

    public static string Run(string root)
    {
        Boundaries();
        History();
        var h=new GoalHistory(4);
        DailyResult prior=null;
        var replay=new GoalHistory(4);
        var morning=new CustomerMorning();
        var regular=new HashSet<string>();
        var days=new List<GoalDay>();
        using var file=new StreamWriter(Path.Combine(root,"observed.csv"));
        GoalTrials.Trial(file,new[]{"guest1","guest2","guest3","guest4"},5,42,"ads",1000,(r,next)=>
        {
            var day=new GoalDay(r,prior,next);
            var done=r.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
            Check(day.Regular==done.Count(v=>regular.Contains(v.Guest)),"regular starts tomorrow");
            foreach(var v in done)
                if(next.RegularSince(v.Guest)==r.Day) regular.Add(v.Guest);
            Check(day.Completed==done.Length && day.Net==r.Net && day.Ads==done.Count(v=>v.Source==ArrivalSource.Advertisement),"ledger");
            morning=morning.Next(r);
            var rebuilt=new GoalDay(r,prior,morning);
            Check(h.Append(day).SequenceEqual(replay.Append(rebuilt)),"replay badges");
            Check(h.CanStart(GoalKind.Regular,7,r.NextTraining.Values.ToArray())==(regular.Count>0),"loyal");
            days.Add(day);
            var now=h.Current;
            var full=new GoalPeriod(days.Skip(Math.Max(0,days.Count-30)));
            Check(now.Net==full.Net && now.Completed==full.Completed && now.Regular==full.Regular &&
                now.Scores.Support==replay.Current.Scores.Support && now.Scores.Comfort==full.Scores.Comfort,"rolling");
            var copy=replay.Current;
            Check(copy.Scores.Quality==now.Scores.Quality && copy.Scores.Popularity==now.Scores.Popularity &&
                copy.Scores.Comfort==now.Scores.Comfort && copy.Grown==now.Grown,"replay scores");
            foreach(int duration in new[]{7,30})
            {
                if(r.Day<duration) continue;
                var period=h.Last(duration);
                var reference=new GoalPeriod(days.Skip(days.Count-duration));
                foreach(GoalKind kind in Enum.GetValues(typeof(GoalKind)))
                    Check(period.Judge(kind,duration)==reference.Judge(kind,duration),"window verdict");
            }
            prior=r;
        });
        Check(h.Unlocked.ContainsKey(Badge.Loyal) && h.Unlocked.ContainsKey(Badge.Seasons) &&
            h.Unlocked.ContainsKey(Badge.Mentor) && h.Unlocked.ContainsKey(Badge.Flyer),"real settlement awards");
        return $"PASS boundaries, 1000 synthetic days, 1000 mock business days and replay; {h.Unlocked.Count} badges";
    }
}

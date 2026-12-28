using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

public static partial class TrainingSaveChecks
{
    static void VerifyGoals(BusinessSave b, PeriodSummary period)
    {
        var rows=b.Goals.Finished.Where(a=>a.EndDay>=period.FirstDay && a.EndDay<=period.LastDay).Reverse().ToArray();
        var g=period.Goals;
        Check(rows.Select(a=>a.Id).SequenceEqual(g.Reviews.Select(r=>r.Attempt.Id)),"posted attempts");
        Check(g.Awards.Count==b.Goals.Unlocked.Count(p=>p.Value>=period.FirstDay && p.Value<=period.LastDay),"awards");
        int wins=rows.Count(a=>a.Status==GoalStatus.Achieved);
        int misses=rows.Count(a=>a.Status==GoalStatus.Missed);
        Check(g.Total.SuccessRate==(wins+misses==0?(double?)null:(double)wins/(wins+misses)) &&
            g.Total.Achieved==wins && g.Total.Missed==misses &&
            g.Total.Abandoned==rows.Count(a=>a.Status==GoalStatus.Abandoned),"rate");
        Check(g.Short.Judged+g.Medium.Judged==wins+misses && g.ByKind.Count==9 &&
            g.ByKind.Values.Sum(c=>c.Achieved)==wins,"breakdown");
        foreach(var review in g.Reviews)
        {
            var a=review.Attempt;
            var p=a.Progress;
            if(p.Days==0)
            {
                Check(review.Operations==null && review.Requirement==null,"empty abandonment");
                continue;
            }
            var ops=review.Operations;
            Check(ops.FirstDay==a.StartDay && ops.LastDay==a.StartDay+p.Days-1 &&
                ops.Net==p.Net && ops.Visits.Count==p.Visits && ops.Completed==p.Completed &&
                ops.Requests==p.Requests && ops.Met==p.Met,"whole attempt");
            Check(ops.Policies.Values.Sum(v=>v.Days.Count)==p.Days &&
                ops.Campaigns.Total.Added.Cost==ops.CampaignCost &&
                ops.Full+ops.Timeout+ops.Closing+ops.Cancelled==p.Visits-p.Completed,"operations");
            if(a.Status==GoalStatus.Abandoned) Check(review.Requirement==null,"abandoned");
            else
            {
                var rule=review.Requirement.Value;
                Check(rule.Met==(a.Status==GoalStatus.Achieved) &&
                    (rule.MissingSamples>0)==(a.Status==GoalStatus.Insufficient),"requirement");
                if(a.Status==GoalStatus.Missed) Check(rule.Shortfall>0,"missed target");
            }
        }
    }

    static void VerifyReport(BusinessSave b,int window,ArrivalKind? filter=null)
    {
        var report=new BusinessAnalysis(b,window,filter);
        var g=report.Goals;
        int day=b.History.Count;
        Check(g.Current.Basis.Days==Math.Min(day,30) && g.Current.Basis.Net==
            b.History.Skip(Math.Max(0,day-30)).Sum(d=>d.Net),"fixed reputation");
        Check(g.Current.Departures==b.History.Skip(Math.Max(0,day-30)).Sum(d=>
            d.Count(VisitStatus.Full)+d.Count(VisitStatus.Timeout)+d.Count(VisitStatus.Closing)),"departures");
        Check((g.Previous!=null)==(day>=60) && (report.Previous!=null)==(day>=2*window),"boundaries");
        Check(g.QualityChange==b.Goals.Current.Scores.Quality-b.Goals.Previous?.Scores.Quality &&
            g.SupportChange==b.Goals.Current.Scores.Support-b.Goals.Previous?.Scores.Support &&
            g.ComfortChange==b.Goals.Current.Scores.Comfort-b.Goals.Previous?.Scores.Comfort &&
            g.PopularityChange==b.Goals.Current.Scores.Popularity-b.Goals.Previous?.Scores.Popularity,"score differences");
        VerifyGoals(b,report.Current);
        if(report.Previous!=null) VerifyGoals(b,report.Previous);
        Check(report.GoalSuccessRateChange==report.Current.Goals.Total.SuccessRate-report.Previous?.Goals.Total.SuccessRate,"rate delta");
        Check(g.Lifetime.Reviews.Count==b.Goals.Finished.Count(a=>a.EndDay<=day),"lifetime");
        Check(g.Records.Sum(r=>r.Wins)==g.Lifetime.Total.Achieved,"wins");
        foreach(var entry in g.Records)
        {
            var a=entry.Best;
            var record=b.Goals.Record(a.Kind,a.Duration,a.Progress.MaxSeats);
            Check(record.Best.Id==a.Id && record.Wins==entry.Wins,"records");
        }
    }

    public static string RunGoalAnalysis(string directory)
    {
        root=directory;
        customers=()=>Profiles();
        customerState=CustomerState;
        format=11;
        var legacy=Load(Guid.NewGuid(),10);
        var old=new BusinessAnalysis(legacy,7);
        Check(old.Goals==null && old.Current.Goals==null && old.GoalSuccessRateChange==null,"legacy");
        var b=Load(Guid.NewGuid(),11);
        VerifyReport(b,7);
        var empty=new BusinessAnalysis(b,7);
        BusinessAnalysis frozen=null;
        int count=0,records=0;
        for(int day=1;day<=65;day++)
        {
            if(day==1)
            {
                b.StartGoal(b.Generation,GoalKind.Black,7);
                b.AbandonGoal(b.Generation,7,b.Goals.Active(7).Id);
            }
            if(day==10)
            {
                b.AbandonGoal(b.Generation,30,b.Goals.Active(30).Id);
                VerifyReport(b,7);
            }
            if(b.Goals.Active(30)==null) b.StartGoal(b.Generation,GoalKind.Volume,30);
            if(b.Goals.Active(7)==null)
                b.StartGoal(b.Generation,day<15?GoalKind.Team:day<40?GoalKind.Quality:GoalKind.Black,7);
            var shifts=b.Suggest(StaffingPolicy.Forecast,4).Schedule;
            if(day%5==0) b.SaveCampaign(b.Generation,4,shifts,Equipment.None,CampaignAd.Flyer,false,true);
            if(day==10)
            {
                b.Open(b.Generation,4,Equipment.None,shifts);
                var f=b.Floor;
                Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"auto");
                while(!f.Finished) Check(f.Advance(f.Revision),"step");
                VerifyReport(b,7);
                b.Close(b.Generation);
                b.PrepareNext(b.Generation);
            }
            else b.BatchCampaignDay(shifts,Equipment.None);
            VerifyReport(b,7);
            VerifyReport(b,30,ArrivalKind.Busy);
            if(day==39)
            {
                frozen=new BusinessAnalysis(b,7,ArrivalKind.Quiet);
                count=b.Goals.Finished.Count;
                records=b.Goals.Finished.Count(a=>a.Status==GoalStatus.Achieved);
            }
        }
        Check(empty.Current.Goals.Reviews.Count==0 && empty.Goals.Lifetime.Awards.Count==0 &&
            empty.Goals.Current.Scores.Quality==null,"empty snapshot");
        Check(frozen.Goals.Lifetime.Reviews.Count==count && frozen.Goals.Records.Sum(r=>r.Wins)==records &&
            frozen.Goals.Previous==null && frozen.Current.Goals.Reviews.Any(r=>r.Operations.Days.Count==30),"frozen");
        var gen=b.Generation;
        var copy=Resume(b);
        VerifyReport(copy,7);
        VerifyReport(copy,30);
        var final=new BusinessAnalysis(copy,30);
        Check(final.Goals.Lifetime.Total.Missed>0 && final.Goals.Lifetime.Total.Achieved>0 &&
            final.Goals.Lifetime.Total.Abandoned==2 && copy.Generation==gen,"mixed outcomes");
        var insufficient=new GoalPeriod(Enumerable.Range(1,7).Select(i=>new GoalDay(i,requests:0,met:0)));
        var missing=insufficient.Requirement(GoalKind.Request,7);
        Check(missing.MissingSamples==7 && missing.Actual==null && missing.Shortfall==null,"no requests");
        var sparse=new GoalAttempt(999,GoalKind.Request,7,1,insufficient,GoalStatus.Insufficient,7);
        var sparseReview=new GoalReview(copy,sparse);
        var onlyMissing=new GoalCounts(new[]{sparse});
        Check(sparseReview.Requirement.Value.MissingSamples==7 && onlyMissing.Insufficient==1 &&
            onlyMissing.SuccessRate==null && onlyMissing.Judged==0,"insufficient not missed");
        foreach(var review in final.Goals.Lifetime.Reviews)
        {
            var a=review.Attempt;
            if(a.Progress.Days==0) continue;
            var days=copy.History.Skip(a.StartDay-1).Take(a.Progress.Days).ToArray();
            Check(review.Operations.Sales==days.Sum(d=>d.Sales) &&
                review.Operations.Expenses==days.Sum(d=>d.Expenses) &&
                review.Operations.Days.Select(d=>d.Day).SequenceEqual(days.Select(d=>d.Day)),"restored details");
        }
        var near=new GoalPeriod(Enumerable.Range(1,7).Select(i=>new GoalDay(i,score:i==1?479:480)));
        Check(Math.Abs(near.Requirement(GoalKind.Quality,7).Shortfall.Value-1.0/42)<1e-10,"no rounding");
        return $"PASS {checks} checks, 65 days, {count} attempts through day 39, "+
            $"{final.Goals.Lifetime.Total.Achieved} achieved, {final.Goals.Lifetime.Total.Missed} missed, 2 abandoned";
    }
}

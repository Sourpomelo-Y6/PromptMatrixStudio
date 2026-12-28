using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static partial class TrainingSaveChecks
{
    static string GoalState(BusinessSave b)
    {
        var g=b.Goals;
        string Period(GoalPeriod p) => p==null ? "-" :
            $"{p.Days}/{p.MaxSeats}/{p.Net}/{p.Visits}/{p.Completed}/{p.Satisfaction}/{p.Wait}/{p.Regular}/"+
            $"{p.Requests}/{p.Met}/{p.TeamDays}/{p.Grown}/{p.BlackDays}/{p.TopEmployee}/{p.TopRequests}";
        string Attempt(GoalAttempt a) => a==null ? "-" :
            $"{a.Id}/{a.Version}/{a.Kind}/{a.StartDay}/{a.Duration}/{a.EndDay}/{a.Status}/{Period(a.Progress)}";
        string Record(GoalAttempt a)
        {
            var record=g.Record(a.Kind,a.Duration,a.Progress.MaxSeats);
            return $"{record.Best?.Id}/{record.Wins}";
        }
        return $"{g.Day}/{g.Title}/{g.NewGuests()}/{Period(g.Current)}/{Period(g.Previous)}|"+
            Attempt(g.Active(7))+"|"+Attempt(g.Active(30))+"|"+
            string.Join(";",g.Finished.Select(a=>Attempt(a)+"/"+Record(a)))+"|"+
            string.Join(";",g.Unlocked.OrderBy(p=>p.Key).Select(p=>$"{p.Key}/{p.Value}"))+"|"+
            string.Join(";",g.LastAwards)+"|"+string.Join(";",g.LastResults.Select(Attempt));
    }

    static BusinessSave ReloadGoals(BusinessSave b)
    {
        var copy=ReloadCampaign(b);
        Check(copy.UsesGoals && GoalState(copy)==GoalState(b),"goal replay "+b.Phase);
        return copy;
    }

    static void GoalDamage()
    {
        var b=Load(Guid.NewGuid(),11);
        var stale=Load(b.Id);
        Reject<InvalidDataException>(()=>b.SaveTitle(b.Generation,Badge.Open));
        Reject<InvalidDataException>(()=>b.StartGoal(b.Generation,GoalKind.Request,7));
        Reject<InvalidDataException>(()=>b.StartGoal(b.Generation,GoalKind.Team,263));
        Locked(b,()=>b.StartGoal(b.Generation,GoalKind.Team,7));
        Check(b.Goals.Active(7)==null && b.Generation==1,"no phantom edit");
        b.StartGoal(b.Generation,GoalKind.Team,7);
        Reject<IOException>(()=>stale.StartGoal(stale.Generation,GoalKind.Volume,30));
        Check(stale.Goals.Active(30)==null,"stale state");
        Reject<IOException>(()=>b.AbandonGoal(1,7,1));
        Reject<InvalidDataException>(()=>b.AbandonGoal(b.Generation,7,2));
        Locked(b,()=>b.AbandonGoal(b.Generation,7,1));
        Check(b.Goals.Active(7)?.Id==1 && b.Goals.Finished.Count==0,"failed abandon");
        b.AbandonGoal(b.Generation,7,1);
        b.StartGoal(b.Generation,GoalKind.Black,7);
        b=ReloadGoals(b);
        Check(b.Goals.Active(7).Id==2 && b.Goals.Finished.Single().Status==GoalStatus.Abandoned,"same morning");
        var store=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id);
        var bytes=store.Load();
        using var header=new MemoryStream();
        using var writer=new BinaryWriter(header);
        writer.Write(GoalTargets.Version); writer.Write(3); writer.Write(1);
        writer.Write((byte)0); writer.Write((byte)7); writer.Write((byte)GoalKind.Team); writer.Write(1L);
        int start=bytes.AsSpan().IndexOf(header.ToArray());
        Check(start>0,"goal header");
        foreach(int offset in new[]{0,4,8,12,13,14,15,23,27,28,29,30,45})
        {
            var bad=(byte[])bytes.Clone();
            bad[start+offset]=255;
            store.Write(bad);
            Reject<InvalidDataException>(()=>Load(b.Id));
            Check(store.Load().SequenceEqual(bad),"reject without rewriting");
        }
        store.Write(bytes);
        File.WriteAllBytes(b.PathName,new byte[]{0});
        Check(!string.IsNullOrEmpty(ReloadGoals(b).Notice),"mirror");
    }

    static BusinessSave GoalRun(int version,bool restart)
    {
        var b=Load(Guid.NewGuid(),version);
        bool goals=version==11;
        for(int day=1;day<=65;day++)
        {
            var buy=day==2?Equipment.WaitingArea:day==15?Equipment.FifthSeat:Equipment.None;
            var plan=b.Suggest(StaffingPolicy.Forecast,4,buy,day==8?new[]{"e"}:null).Schedule;
            b.SaveTraining(b.Generation,"a",TrainingPolicy.Speed);
            if(day%10==0) b.SaveCampaign(b.Generation,4,plan,buy,CampaignAd.Flyer,false,true);
            else b.SaveDraft(b.Generation,4,plan,buy);
            if(goals)
            {
                if(day==2)
                {
                    Locked(b,()=>b.SaveTitle(b.Generation,Badge.Open));
                    Check(b.Goals.Title==null,"title rollback");
                    b.SaveTitle(b.Generation,Badge.Open);
                }
                if(day==10)
                {
                    b.AbandonGoal(b.Generation,30,b.Goals.Active(30).Id);
                    b.SaveTitle(b.Generation,null);
                }
                if(b.Goals.Active(30)==null) b.StartGoal(b.Generation,GoalKind.Volume,30);
                if(b.Goals.Active(7)==null)
                {
                    var kind=day<10?GoalKind.Team:day<30?GoalKind.Quality:GoalKind.Request;
                    b.StartGoal(b.Generation,b.CanStartGoal(kind,7)?kind:GoalKind.Black,7);
                }
                Check(b.Draft!=null && b.PlannedTraining("a")==TrainingPolicy.Speed &&
                    (day%10!=0 || b.CurrentCampaign.Ad==CampaignAd.Flyer),"draft retained");
                if(restart) b=ReloadGoals(b);
            }
            b.OpenDraft(b.Generation);
            var floor=b.Floor;
            Check(floor.ChangeMode(floor.Revision,ServiceMode.Automatic),"automatic");
            Check(floor.Advance(floor.Revision),"first step");
            if(restart && day<=12)
            {
                Reject<InvalidDataException>(()=>b.SaveTitle(b.Generation,null));
                b=ReloadGoals(b);
                floor=b.Floor;
            }
            while(!floor.Finished) Check(floor.Advance(floor.Revision),"advance");
            if(restart && day==5)
            {
                b=ReloadGoals(b);
                string before=GoalState(b);
                Locked(b,()=>b.Close(b.Generation));
                Check(GoalState(b)==before,"failed settlement");
            }
            b.Close(b.Generation);
            if(restart)
            {
                b=ReloadGoals(b);
                string posted=GoalState(b);
                long gen=b.Generation;
                b.Close(gen);
                Check(b.Generation==gen && GoalState(b)==posted,"duplicate close");
                Reject<InvalidDataException>(()=>b.StartGoal(gen,GoalKind.Black,7));
            }
            b.PrepareNext(b.Generation);
        }
        return restart?ReloadGoals(b):b;
    }

    public static string RunGoals(string directory)
    {
        root=directory;
        customers=()=>Profiles();
        customerState=CustomerState;
        for(int v=5;v<=10;v++)
        {
            var old=Load(Guid.NewGuid(),v);
            Reject<InvalidDataException>(()=>old.StartGoal(old.Generation,GoalKind.Black,7));
            old=Load(old.Id);
            Check(old.RuleVersion==v && !old.UsesGoals && old.Goals==null,"legacy "+v);
        }
        format=11;
        GoalDamage();
        var live=GoalRun(11,false);
        var replay=GoalRun(11,true);
        var legacy=GoalRun(10,false);
        Check(GoalState(live)==GoalState(replay) && State(live)==State(replay),"continuous vs resumed");
        Check(Routes(live)==Routes(replay) && Routes(live)==Routes(legacy) &&
            CustomerState(live)==CustomerState(legacy),"same sales and customers");
        Check(replay.Goals.Previous!=null && replay.Goals.Finished.Any(a=>a.Status==GoalStatus.Achieved) &&
            replay.Goals.Finished.Any(a=>a.Status==GoalStatus.Abandoned) && replay.Goals.Title==null,"history");
        return $"PASS format 11: {checks} checks, {restores} restores, 65 days x 3, "+
            $"{replay.Goals.Finished.Count} finished, {replay.Goals.Unlocked.Count} badges";
    }
}

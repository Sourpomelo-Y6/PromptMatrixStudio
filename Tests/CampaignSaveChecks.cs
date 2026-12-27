using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class BusinessSave
    {
        // Same batching as the previous endurance fixture. Only the morning is written to disk.
        internal void BatchCampaignDay(WorkSchedule shifts, Equipment buy)
        {
            var floor=NewFloor(4,buy,shifts,false);
            var capture=new FixtureJournal(file.Fingerprint,Policy,true){Seating=Customers};
            book.Open(floor,buy);
            floor.Attach(capture);
            Require(floor.ChangeMode(floor.Revision,ServiceMode.Automatic));
            while(!floor.Finished) Require(floor.Advance(floor.Revision));
            book.Close(floor);
            journals.Add(capture.Bytes);
            if(buy==Equipment.WaitingArea) PurchaseDay=book.NextDay-1;
            Generation+=2+floor.Generation;
            Save(BusinessPhase.Preparing);
        }
    }
}

public static partial class TrainingSaveChecks
{
    static string Routes(BusinessSave b) =>
        string.Join(";",b.History.Select(d=>$"{d.Costs.Campaign.Ad}/{d.Costs.Campaign.Spread}/"+
            $"{d.Costs.Campaign.EventCost}/{d.Expenses}/{d.Closing}/"+
            string.Join(",",d.Visits.Select(v=>$"{v.Guest}/{v.Arrival}/{v.Source}/{v.Status}/{v.Paid}"))));

    static void Year()
    {
        var b=Load(Guid.NewGuid(),10);
        using var log=new StreamWriter(Path.Combine(root,"timings.csv")){AutoFlush=true};
        log.WriteLine("day,bytes,restoreMs,advanceSaveMs,visits,costs,balance");
        for(int day=1;day<=1000;day++)
        {
            bool sample=day==30 || day==100 || day==365 || day==1000;
            var buy=day==2?Equipment.WaitingArea:day==10?Equipment.Comfort:day==15?Equipment.FifthSeat:
                day==20?Equipment.RestRoom:Equipment.None;
            var advice=b.Suggest(StaffingPolicy.Forecast,4,buy,day==5?new[]{"e"}:null);
            bool seasonal=(day-1)%30>=27;
            if(day>5 && (seasonal || sample || day%10==0))
                b.SaveCampaign(b.Generation,4,advice.Schedule,buy,CampaignAd.Flyer,seasonal,true);
            var schedule=b.Suggest(StaffingPolicy.Forecast,4,buy,day==5?new[]{"e"}:null).Schedule;
            if(!sample) { b.BatchCampaignDay(schedule,buy); continue; }
            b.Open(b.Generation,4,buy,schedule);
            var f=b.Floor;
            Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"auto");
            var times=new List<double>();
            while(!f.Finished)
            {
                var t=Stopwatch.StartNew();
                Check(f.Advance(f.Revision),"step");
                times.Add(t.Elapsed.TotalMilliseconds);
            }
            b.Close(b.Generation);
            b.PrepareNext(b.Generation);
            var timer=Stopwatch.StartNew();
            var copy=Load(b.Id);
            timer.Stop();
            Check(copy.RuleVersion==10 && copy.Generation==b.Generation && copy.Balance==b.Balance &&
                copy.CurrentCampaign==null && Routes(copy)==Routes(b) && CustomerState(copy)==CustomerState(b),"year");
            times.Sort();
            log.WriteLine(FormattableString.Invariant($"{day},{new FileInfo(b.PathName).Length},{timer.Elapsed.TotalMilliseconds:F2},{times[times.Count/2]:F2},{b.History.Sum(d=>d.Visits.Count)},{b.History.Sum(d=>d.Costs.Campaign.Total)},{b.Balance}"));
            b=copy;
        }
    }

    public static string RunCampaigns(string directory,bool longRun)
    {
        root=directory;
        format=10;
        customers=()=>Profiles();
        customerState=CustomerState;
        if(longRun) Year();
        else ShortRun();
        return $"PASS format 10, {checks} checks, {restores} short-run restores";
    }

    static BusinessSave ReloadCampaign(BusinessSave b)
    {
        var copy=Resume(b);
        var p=b.CurrentCampaign;
        var q=copy.CurrentCampaign;
        Check((p==null)==(q==null) && copy.UsesCampaigns && Routes(copy)==Routes(b),"campaign history");
        if(p!=null)
        {
            Check(q.Ad==p.Ad && q.EventRequested==p.EventRequested && q.Spread==p.Spread &&
                q.Arrivals.SequenceEqual(p.Arrivals) && q.Total==p.Total && q.Trimmed==p.Trimmed &&
                q.EventFallback==p.EventFallback && q.Forecast.Outlook==p.Forecast.Outlook &&
                copy.CurrentCosts.Total==b.CurrentCosts.Total,"campaign draft");
            if(b.Floor!=null)
                Check(copy.Floor.Visits.Select(v=>v.Source).SequenceEqual(b.Floor.Visits.Select(v=>v.Source)),"sources");
        }
        return copy;
    }

    static void CampaignDamage()
    {
        var b=Load(Guid.NewGuid(),10);
        var old=Load(b.Id);
        var advice=b.Suggest(StaffingPolicy.Forecast,2);
        var shifts=advice.Edit(Staff.Take(4).ToDictionary(s=>s,s=>s=="a"?ShiftKind.FullDay:ShiftKind.Off));
        void Save()=>b.SaveCampaign(b.Generation,2,shifts,Equipment.None,CampaignAd.Social);
        Reject<InvalidOperationException>(()=>b.SaveCampaign(b.Generation,2,shifts,Equipment.None,CampaignAd.None,true));
        Reject<InvalidOperationException>(()=>b.SaveCampaign(b.Generation,2,shifts,Equipment.None,CampaignAd.Large));
        Locked(b,Save);
        Check(b.CurrentCampaign==null && b.Draft==null,"failed campaign write");
        Save();
        Reject<IOException>(()=>old.SaveCampaign(old.Generation,2,shifts,Equipment.None,CampaignAd.Social));
        var plan=b.CurrentPlan;
        Locked(b,()=>b.SaveCampaign(b.Generation,2,shifts,Equipment.None,CampaignAd.None));
        Check(b.CurrentPlan==plan && b.CurrentCampaign.Ad==CampaignAd.Social,"failed replacement");
        var storage=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id);
        var bytes=storage.Load();
        // Locate the full selection header, then alter fields inside a valid storage envelope.
        using var buf=new MemoryStream();
        using var w=new BinaryWriter(buf);
        w.Write((byte)1); w.Write(true); w.Write((byte)2); w.Write((byte)0);
        foreach(var id in Staff) w.Write(false);
        w.Write((byte)CampaignAd.Social); w.Write(false); w.Write(false);
        w.Write(300); w.Write(0); w.Write(0); w.Write(false);
        int index=bytes.AsSpan().IndexOf(buf.ToArray());
        Check(index>0,"campaign header");
        foreach(int offset in new[]{0,1,2,9,10,11,12,16,20,24,25})
        {
            var bad=(byte[])bytes.Clone();
            bad[index+offset]=255;
            storage.Write(bad);
            Reject<InvalidDataException>(()=>Load(b.Id));
            Check(storage.Load().SequenceEqual(bad),"preserve bad slot");
        }
        storage.Write(bytes);
        b=ReloadCampaign(b);
        b.SaveCampaign(b.Generation,2,shifts,Equipment.None,CampaignAd.None);
        b=ReloadCampaign(b);
        Check(b.CurrentCampaign.Total==0 && b.CurrentPlan==b.CurrentCampaign.Natural,"clear ad");
        b.SaveCampaign(b.Generation,2,shifts,Equipment.None,CampaignAd.Social);
        b.SaveDraft(b.Generation,4,b.Suggest(StaffingPolicy.Forecast,4).Schedule);
        b=ReloadCampaign(b);
        Check(b.CurrentCosts.Shortfall(b.Balance)>0,"edited funding");
        Reject<InvalidDataException>(()=>b.OpenDraft(b.Generation));
        Check(b.Phase==BusinessPhase.Preparing,"failed open");
    }

    static BusinessSave CampaignPlay(bool restart)
    {
        var b=Load(Guid.NewGuid(),10);
        for(int day=1;day<=31;day++)
        {
            var buy=day==6?Equipment.WaitingArea:day==12?Equipment.FifthSeat:Equipment.None;
            var hires=day==8?new[]{"e"}:null;
            var advice=b.Suggest(StaffingPolicy.Forecast,4,buy,hires);
            var shifts=advice.Schedule;
            var ad=day==1?CampaignAd.Social:day==2?CampaignAd.None:
                day==16?CampaignAd.Regulars:day==29?CampaignAd.Large:CampaignAd.Flyer;
            if(day==1)
                shifts=advice.Edit(Staff.Take(4).ToDictionary(s=>s,s=>s=="a"?ShiftKind.FullDay:ShiftKind.Off));
            bool participate=day>=28 && day<=30;
            var preview=b.PreviewCampaign(4,shifts,buy,ad,participate,ad==CampaignAd.Flyer);
            if(preview.Issue==CampaignIssue.EventFull) participate=false;
            b.SaveCampaign(b.Generation,4,shifts,buy,ad,participate,ad==CampaignAd.Flyer);
            var selected=b.CurrentCampaign;
            if(day==8)
            {
                b.SaveDraft(b.Generation,2,b.Suggest(StaffingPolicy.Forecast,2).Schedule);
                if(restart) b=ReloadCampaign(b);
                Check(b.PreviewCampaign(2,b.Draft,Equipment.None,ad,false,true).Arrivals.SequenceEqual(selected.Arrivals),
                    "fixed morning after removing hire");
            }
            b.SaveDraft(b.Generation,4,shifts,buy,policy:(ServicePolicy)(day%3),
                trainingId:"a",trainingPolicy:TrainingPolicy.Speed);
            if(restart) b=ReloadCampaign(b);
            Check(b.CurrentPlan.Times.SequenceEqual(selected.Forecast.Times),"draft forecast");
            if(day==8) Locked(b,()=>b.OpenDraft(b.Generation));
            b.OpenDraft(b.Generation);
            if(restart) b=ReloadCampaign(b);
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"mode");
            while(!b.Floor.Finished)
            {
                Check(b.Floor.Advance(b.Floor.Revision),"advance");
                if(restart && (b.Floor.Time==5 || b.Floor.Finished)) b=ReloadCampaign(b);
            }
            if(day==28) Locked(b,()=>b.Close(b.Generation));
            var result=b.Close(b.Generation);
            Check(result.Visits.Select(v=>v.Source).SequenceEqual(selected.Arrivals.Select(v=>v.Source)) &&
                result.Costs.Campaign.Total==selected.Total && result==b.Close(b.Generation),"settle once");
            if(restart) b=ReloadCampaign(b);
            b.PrepareNext(b.Generation);
            if(restart) b=ReloadCampaign(b);
            Check(b.CurrentCampaign==null && b.Draft==null && b.CampaignOn(day).Total==selected.Total,"next day");
        }
        return b;
    }

    static void ShortRun()
    {
        CampaignDamage();
        Intervention();
        var original=CampaignPlay(false);
        var resumed=CampaignPlay(true);
        Check(State(original)==State(resumed) && Routes(original)==Routes(resumed),"continuous vs restarted");
        Check(resumed.History.Any(d=>d.Costs.Campaign.EventCost>0),"seasonal");
        var legacy=Load(Guid.NewGuid(),9);
        Reject<InvalidDataException>(()=>legacy.SaveCampaign(legacy.Generation,4,
            legacy.Suggest(StaffingPolicy.Forecast,4).Schedule,Equipment.None,CampaignAd.None));
        Check(!Load(legacy.Id).UsesCampaigns,"format 9 unchanged");
    }
}

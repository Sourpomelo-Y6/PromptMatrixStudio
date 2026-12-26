using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class EquipmentSaveChecks
{
    const Equipment W=Equipment.WaitingArea, C=Equipment.Comfort, S=Equipment.FifthSeat, R=Equipment.RestRoom;
    static readonly string[] Staff={"A","B","C","D","E"}, Guests={"one","two","three","four"};
    static readonly string Fingerprint=new string('e',64);
    static string root;
    static int checks, restores, five, deadlines;

    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception(label);
        checks++;
    }

    static ManualFloor Factory(uint seed,int seats,int cap) =>
        new ManualFloor(Staff,Guests,(s,g,i,n)=>new NormalPlaySessionV3(new[]{"talk"},i,true,n,
            (t,a,r)=>a==NormalPlayRulesV2.Match,(a,b,c,d)=>new NormalPlayAsset("mock","mock.png","mock","mock")),
            seed,seats,capacity:cap,interactions:new[]{"talk"});

    static BusinessSave Load(Guid id,int starters=0) =>
        new BusinessSave(root,StudioStorage.ResolveDataFile,Fingerprint,id,Factory,starters>0,
            Guests,starters>0?(uint?)42:null,starters>0?Staff.Take(starters):null,newEquipment:starters>0);

    static string Shifts(WorkSchedule s)=>s==null?"-":string.Join(",",s.Shifts.OrderBy(p=>p.Key)
        .Select(p=>$"{p.Key}/{p.Value.Kind}/{p.Value.Fatigue}"));

    static string State(BusinessSave b)=>
        $"{b.Generation}:{b.Phase}:{b.Balance}:{b.PurchaseDay}:{b.Owned}:{b.DraftPurchases}:"+
        $"{b.DraftSeats}:{b.DraftDeferred}:{Shifts(b.Draft)}:{Shifts(b.Floor?.Schedule)}:"+
        $"{b.CurrentPlan.Day}:{string.Join(",",b.CurrentPlan.Guests)}:{string.Join(",",b.HiredOn.OrderBy(p=>p.Key))}:"+
        string.Join(";",b.History.Select(d=>
            $"{d.Day}:{d.Seats}:{d.Opening}:{d.Sales}:{d.Closing}:{d.Costs.Purchased}:{d.Costs.Owned}:"+
            $"{d.Costs.Purchase}:{d.Costs.Maintenance}:{d.RecoveredBeforeOpening}:{Shifts(d.Schedule)}:"+
            $"{string.Join(",",d.NextFatigue.OrderBy(p=>p.Key))}:"+
            string.Join(",",d.Visits.Select(v=>$"{v.Guest}/{v.Status}/{v.Employee}/{v.Paid}/{v.Satisfaction}/{v.WaitReasons}"))));

    static BusinessSave Resume(BusinessSave b)
    {
        var c=Load(b.Id);
        Check(c.RuleVersion==6 && c.UsesEquipment && c.UsesStaffing && State(c)==State(b),"resume "+b.Phase);
        if(b.Floor!=null || b.Draft!=null)
            Check(b.CurrentCosts.Equals(c.CurrentCosts),"quote");
        if(b.Floor!=null)
        {
            var f=b.Floor;
            var g=c.Floor;
            Check(f.SeatCount==g.SeatCount && f.WaitingCapacity==g.WaitingCapacity &&
                f.WaitingPatience==g.WaitingPatience && f.Mode==g.Mode && f.Time==g.Time && f.Sales==g.Sales,"floor");
            Check(f.Visits.Select(v=>(v.Id,v.Status,v.Employee,v.Seat,f.Remaining(v)))
                .SequenceEqual(g.Visits.Select(v=>(v.Id,v.Status,v.Employee,v.Seat,g.Remaining(v)))),"visits");
            if(g.Occupied.Count()==5) five++;
            if(g.WaitingPatience==5 && g.Queue.Any(v=>g.Remaining(v)==1)) deadlines++;
        }
        restores++;
        return c;
    }

    static BusinessSave Play(bool restart,bool solo)
    {
        var b=Load(Guid.NewGuid(),solo?1:4);
        bool purchased=false;
        for(int day=1;day<=14;day++)
        {
            var buy=solo?(b.NeedsRecovery && !purchased?R:Equipment.None):
                day==2?W:day==5?C|S|R:Equipment.None;
            var advice=b.Suggest(StaffingPolicy.Forecast,4,buy,!solo && day==3?new[]{"E"}:null);
            var plan=advice.Schedule;
            if(!solo && day>=5)
                plan=advice.Edit(plan.Shifts.ToDictionary(p=>p.Key,p=>p.Value.Fatigue==100?ShiftKind.Off:ShiftKind.FullDay));
            if(solo && b.NeedsRecovery)
                Check(plan.Shifts["A"].Fatigue==(purchased?30:50),"morning");
            b.SaveDraft(b.Generation,4,plan,buy);
            if(restart) b=Resume(b);
            Check(b.DraftPurchases==buy && (b.Owned & buy)==0,"draft");
            b.OpenDraft(b.Generation);
            purchased|=buy!=Equipment.None;
            if(restart) b=Resume(b);
            Check(b.CurrentCosts.Purchased==buy && b.Draft==null && b.DraftPurchases==0,"open");
            if(!solo && day>=5)
                Check(b.Floor.SeatCount==5 && b.Floor.WaitingPatience==5 && b.CurrentCosts.Maintenance==95,"applied");
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"mode");
            while(!b.Floor.Finished)
            {
                Check(b.Floor.Advance(b.Floor.Revision),"advance");
                if(restart && !solo && day>=5 && ((five==0 && b.Floor.Occupied.Count()==5) ||
                    (deadlines==0 && b.Floor.Queue.Any(v=>b.Floor.Remaining(v)==1)) ||
                    day==5 && (b.Floor.Time==7 || b.Floor.Time==8))) b=Resume(b);
            }
            if(restart) b=Resume(b);
            b.Close(b.Generation);
            if(restart) b=Resume(b);
            long generation=b.Generation;
            Check(b.Close(generation).Closing==b.Balance && b.Generation==generation,"once");
            b.PrepareNext(b.Generation);
            if(restart) b=Resume(b);
        }
        Check(b.History.Sum(d=>d.Costs.Purchase)==(solo?800:6100),"purchase once");
        if(solo) Check(b.RecoveryDays.Count()>=2,"multiple recoveries");
        return b;
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch(InvalidDataException) { checks++; return; }
        catch(InvalidOperationException) { checks++; return; }
        throw new Exception("invalid equipment accepted");
    }

    static void DraftAndDamage()
    {
        var b=Load(Guid.NewGuid(),4);
        var stale=Load(b.Id);
        var advice=b.Suggest(StaffingPolicy.Forecast,4,W|R,new[]{"E"});
        b.SaveDraft(b.Generation,4,advice.Schedule,W|R);
        try { stale.Open(stale.Generation,4,R,stale.Suggest(StaffingPolicy.Sales,4).Schedule); throw new Exception("stale"); }
        catch(IOException) { Check(stale.Owned==0 && stale.Floor==null,"stale opening"); }
        b=Resume(b);
        Check(b.CurrentCosts.Shortfall(b.Balance)>0,"unfunded");
        Reject(()=>b.OpenDraft(b.Generation));
        Reject(()=>b.SaveDraft(b.Generation,4,advice.Schedule,S));
        Reject(()=>b.SaveDraft(b.Generation,4,advice.Schedule,W|C));
        Reject(()=>b.SaveDraft(b.Generation,4,advice.Schedule,R,true));
        b=Resume(b);
        var plan=b.Suggest(StaffingPolicy.Sales,4).Schedule;
        b.SaveDraft(b.Generation,4,plan);
        b=Resume(b);
        Check(b.DraftPurchases==0 && b.HiredOn.Count==4 && b.Balance==2500,"cancel");
        b.SaveDraft(b.Generation,4,plan,R);
        var store=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id);
        var bytes=store.Load();
        Check(BitConverter.ToInt32(bytes,0)==6,"format");
        // Draft: mask, deferred, four shifts, one absent candidate, owned mask, six Int64 costs.
        int owned=bytes.Length-49;
        int mask=owned-27;
        Check(bytes[owned]==(byte)R && bytes[mask]==(byte)R,"draft layout");
        foreach(int offset in new[]{mask,owned,owned+1,owned+9,owned+41})
        {
            var bad=(byte[])bytes.Clone();
            bad[offset]^=(byte)(offset==mask?128:1);
            store.Write(bad);
            Reject(()=>Load(b.Id));
            Check(store.Load().SequenceEqual(bad),"preserve invalid data");
        }
        store.Write(bytes);
        b=Resume(b);
        b.OpenDraft(b.Generation);
        b=Resume(b);
        Check(b.Owned==R && b.Floor.WaitingCapacity==2 && !b.PurchaseDay.HasValue,"room only");
        File.WriteAllBytes(b.PathName,new byte[]{0});
        Check(!string.IsNullOrEmpty(Resume(b).Notice),"mirror");
    }

    static void ManualFifth(BusinessSave b)
    {
        var plan=b.Suggest(StaffingPolicy.Sales,4).Schedule;
        b.Open(b.Generation,4,schedule:plan);
        var f=b.Floor;
        Check(f.Advance(f.Revision),"arrivals");
        var id=f.Queue.First().Id;
        var suggestion=f.Recommend(id);
        Check(f.Seat(f.Revision,id,5,suggestion.Employee,suggestion.Initial),"manual fifth");
        b=Resume(b);
        f=b.Floor;
        Check(f.Occupied.Single().Seat==5,"seat restored");
        Check(f.ChangeMode(f.Revision,ServiceMode.SemiAutomatic),"semi");
        while(!f.Finished) Check(f.Advance(f.Revision,true),"semi progress");
        b=Resume(b);
        long before=b.Balance;
        using(var gate=new FileStream(b.PathName+".lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            try { b.Close(b.Generation); throw new Exception("locked save"); }
            catch(IOException) { Check(b.Balance==before && b.Phase==BusinessPhase.Serving,"not posted"); }
        }
        b=Resume(b);
        var d=b.Close(b.Generation);
        Check(Resume(b).Balance==before+d.Sales-d.Expenses && d.Costs.Purchase==0,"retry once");
    }

    public static string Run(string directory)
    {
        root=directory;
        DraftAndDamage();
        var a=Play(false,false);
        var b=Play(true,false);
        Check(State(a)==State(b) && five>0 && deadlines>0,$"continuous, five={five}, deadlines={deadlines}");
        Check(State(Play(false,true))==State(Play(true,true)),"solo");
        long balance=b.Balance;
        ManualFifth(b);
        return $"PASS {checks} checks, {restores} restores, day 14 balance {balance}, five={five}, deadlines={deadlines}";
    }
}

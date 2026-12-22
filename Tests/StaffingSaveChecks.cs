using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class StaffingSaveChecks
{
    static readonly string[] Employees = {"A","B","C","D","E"};
    static readonly string[] Guests = {"one","two"};
    static readonly string Fingerprint = new string('c',64);
    static string root;
    static int checks, resumes;

    static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static ManualFloor Factory(uint seed,int seats,int capacity) =>
        new ManualFloor(Employees,Guests,(s,g,i,n)=>new NormalPlaySessionV3(new[]{"talk"},i,true,2u,
            (a,b,c)=>true,(a,b,c,d)=>new NormalPlayAsset("mock","mock.png","台詞","描写")),
            seed,seats,capacity:capacity,interactions:new[]{"talk"});

    static BusinessSave Load(Guid id,int starters=0) =>
        new BusinessSave(root,StudioStorage.ResolveDataFile,Fingerprint,id,Factory,starters>0,
            Guests,starters>0?(uint?)42:null,starters>0?Employees.Take(starters):null);

    static string Shifts(WorkSchedule s) => s==null?"-":string.Join(",",s.Shifts.OrderBy(p=>p.Key)
        .Select(p=>$"{p.Key}/{p.Value.Kind}/{p.Value.Fatigue}"));
    static string History(BusinessSave b) => string.Join(";",b.History.Select(d=>
        $"{d.Day}:{d.Opening}:{d.Sales}:{d.Closing}:{d.Costs.Wages}:{d.Costs.Hiring}:{d.Costs.Retainers}:"+
        $"{d.Deferred}:{d.RecoveredBeforeOpening}:{Shifts(d.Schedule)}:{string.Join(",",d.NextFatigue.OrderBy(p=>p.Key))}:"+
        string.Join(",",d.Visits.Select(v=>$"{v.Guest}/{v.Status}/{v.Employee}/{v.ExtensionSteps}/{v.Paid}/{v.RawSatisfaction}/{v.Satisfaction}/{v.Fallback}"))));
    static string State(BusinessSave b) =>
        $"{b.Generation}:{b.Phase}:{b.Balance}:{b.PurchaseDay}:{b.Plans.Count}:{b.CurrentPlan.Day}:"+
        $"{string.Join(",",b.CurrentPlan.Guests)}:{string.Join(",",b.HiredOn.OrderBy(p=>p.Key))}:"+
        $"{b.DraftSeats}:{b.DraftPurchase}:{b.DraftDeferred}:{Shifts(b.Draft)}:{Shifts(b.Floor?.Schedule)}:"+
        $"{b.Floor?.Time}:{b.Floor?.Mode}:{b.Floor?.Sales}:"+History(b);

    static BusinessSave Resume(BusinessSave b)
    {
        var copy=Load(b.Id);
        Check(copy.RuleVersion==5 && State(copy)==State(b),"resume "+b.Phase);
        if (b.Floor!=null)
        {
            Check(b.CurrentCosts.Total==copy.CurrentCosts.Total,"costs");
            Check(b.Floor.Visits.Select(v=>(v.Id,v.Employee,v.ExtensionSteps,v.Status))
                .SequenceEqual(copy.Floor.Visits.Select(v=>(v.Id,v.Employee,v.ExtensionSteps,v.Status))),"visits");
        }
        resumes++;
        return copy;
    }

    static WorkSchedule Plan(BusinessSave b,int count,bool shortShift=false)
    {
        var previous=b.History.LastOrDefault()?.NextFatigue;
        int Fatigue(string id)=>previous!=null && previous.TryGetValue(id,out int n)?
            (b.NeedsRecovery && count==previous.Count?50:n):0;
        var ids=Employees.Take(count).OrderBy(Fatigue).ToArray();
        return new WorkSchedule(ids.Select((id,i)=>new KeyValuePair<string,EmployeeShift>(id,
            new EmployeeShift(Fatigue(id)==100 || i>=4?ShiftKind.Off:shortShift?ShiftKind.Early:
                i==0 && count>1?ShiftKind.Early:i==1?ShiftKind.Late:ShiftKind.FullDay,Fatigue(id)))));
    }

    static BusinessSave Play(bool resume)
    {
        var b=Load(Guid.NewGuid(),4);
        Check(b.Balance==2500 && b.Candidates.Single()=="E","start");
        for(int day=1;day<=11;day++)
        {
            if(day==1)
            {
                b.SaveDraft(b.Generation,4,Plan(b,5),true);
                if(resume) b=Resume(b);
                Check(b.Quote(true).Shortfall(b.Balance)>0 && b.HiredOn.Count==4 && b.PurchaseDay==null,"draft");
                try { b.OpenDraft(b.Generation); throw new Exception("unfunded"); }
                catch(InvalidDataException) { Check(b.Phase==BusinessPhase.Preparing,"unfunded rejected"); }
            }
            bool hire=day>=3;
            b.SaveDraft(b.Generation,4,Plan(b,hire?5:4),day==2);
            if(resume) b=Resume(b);
            long balance=b.Balance;
            b.OpenDraft(b.Generation);
            if(resume) b=Resume(b);
            Check(b.Balance==balance && b.Draft==null && b.CurrentCosts.Hiring==(day==3?3000:0),"open");
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"automatic");
            for(int step=0;!b.Floor.Finished && step<60;step++)
            {
                Check(b.Floor.Advance(b.Floor.Revision),"step "+b.Floor.Error);
                if(resume && day==1 && (step==6 || step==7 || step==8 || step==19)) b=Resume(b);
            }
            if(resume) b=Resume(b);
            b.Close(b.Generation);
            if(resume) b=Resume(b);
            long gen=b.Generation;
            Check(b.Close(gen).Closing==b.Balance && b.Generation==gen,"idempotent");
            Check(b.History.Last().HiredOn.Count==(hire?5:4),"roster");
            b.PrepareNext(b.Generation);
            if(resume) b=Resume(b);
        }
        Check(b.HiredOn["E"]==3 && b.PurchaseDay==2 && b.History.Sum(d=>d.Costs.Hiring)==3000,"hire");
        Check(b.History.SelectMany(d=>d.Visits).Any(v=>v.ExtensionSteps>0),"extension");
        return b;
    }

    static void Solo()
    {
        var b=Load(Guid.NewGuid(),1);
        for(int day=1;day<=12;day++)
        {
            b.Open(b.Generation,2,schedule:Plan(b,1));
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"solo");
            while(!b.Floor.Finished) Check(b.Floor.Advance(b.Floor.Revision),"solo step");
            b.Close(b.Generation);
            b.PrepareNext(b.Generation);
            b=Resume(b);
        }
        Check(b.RecoveryDays.Any() && b.History.Count==12,"recovery");
    }

    static void Deferred()
    {
        // No seating. With four early shifts the daily cost is 820 and the third morning has 860.
        var b=Load(Guid.NewGuid(),4);
        for(int day=1;day<=5;day++)
        {
            var plan=Plan(b,4,true);
            if(day>3)
            {
                var prior=b.History.Last().NextFatigue;
                plan=new WorkSchedule(Employees.Take(4).ToDictionary(id=>id,
                    id=>new EmployeeShift(id=="A"?ShiftKind.Early:ShiftKind.Off,prior[id])));
                Check(b.CanDefer(plan),"defer available");
                b.SaveDraft(b.Generation,2,plan,defer:true);
                b=Resume(b);
                b.OpenDraft(b.Generation);
                b=Resume(b);
            }
            else b.Open(b.Generation,2,schedule:plan);
            while(!b.Floor.Finished) Check(b.Floor.Advance(b.Floor.Revision,true),"no service");
            b.Close(b.Generation);
            b=Resume(b);
            Check(b.History.Last().Deferred==(day>3),"defer posting");
            b.PrepareNext(b.Generation);
        }
        b=Resume(b);
        var min=new WorkSchedule(Employees.Take(4).ToDictionary(id=>id,
            id=>new EmployeeShift(id=="A"?ShiftKind.Early:ShiftKind.Off,0)));
        Check(b.Balance==-1000 && !b.CanDefer(min),"defer limit survives restart");
    }

    static void ManualPayment()
    {
        var b=Load(Guid.NewGuid(),4);
        b.Open(b.Generation,4,schedule:Plan(b,4));
        var f=b.Floor;
        Check(f.Advance(f.Revision),"manual arrivals");
        var id=f.Queue.First().Id;
        Check(!f.Seat(f.Revision,id,1,"B","talk") && f.Seat(f.Revision,id,1,"A","talk"),"manual shift");
        for(int i=0;i<4;i++)
        {
            Check(f.Reserve(f.Revision,id,NormalPlayRulesV2.Match) &&
                f.Advance(f.Revision,true) && f.Read(f.Revision,id),"manual step");
        }
        Check(f.ConfirmEnd(f.Revision,id),"end");
        b=Resume(b);
        f=b.Floor;
        Check(f.Sales==0 && f.Settle(f.Revision,id)?.Paid>0,"manual payment");
        int paid=f.Sales;
        b=Resume(b);
        f=b.Floor;
        Check(f.Settle(f.Revision,id)?.Paid==paid && f.Sales==paid,"no duplicate");
        while(!f.Finished) Check(f.Advance(f.Revision,true),"manual closing");
        b.Close(b.Generation);
        b=Resume(b);
        Check(b.Balance==2500+paid-b.History.Single().Expenses,"once");
    }

    static void Damage()
    {
        var b=Load(Guid.NewGuid(),4);
        var stale=Load(b.Id);
        b.SaveDraft(b.Generation,4,Plan(b,4));
        try { stale.SaveDraft(stale.Generation,4,Plan(stale,4)); throw new Exception("stale"); }
        catch(IOException) { Check(stale.Draft==null,"stale rejected"); }
        b=Resume(b);
        b.OpenDraft(b.Generation);
        var store=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id);
        var bytes=store.Load();
        Check(BitConverter.ToInt32(bytes,0)==5,"format");
        // Empty active journal follows six Int64 cost fields and the four staff + one candidate.
        int costs=bytes.Length-4-48;
        int shifts=costs-1-4*6;
        foreach(int offset in new[]{shifts-1,shifts,shifts+1,shifts+2,costs,costs+8,costs+16,costs+24,costs+32,costs+40})
        {
            var bad=(byte[])bytes.Clone();
            bad[offset]^=(byte)(offset==shifts?128:1);
            store.Write(bad);
            try { Load(b.Id); throw new Exception("damage "+offset); }
            catch(InvalidDataException) { Check(store.Load().SequenceEqual(bad),"damage unchanged"); }
        }
        store.Write(bytes);
        File.WriteAllBytes(b.PathName,new byte[]{0});
        Check(!string.IsNullOrEmpty(Resume(b).Notice),"mirror");
    }

    public static string Run(string directory)
    {
        root=directory;
        Damage();
        var a=Play(false);
        var b=Play(true);
        Check(State(a)==State(b),"same as continuous");
        Solo();
        Deferred();
        ManualPayment();
        return $"PASS {checks} checks, {resumes} restores, day 11 balance {b.Balance}";
    }
}

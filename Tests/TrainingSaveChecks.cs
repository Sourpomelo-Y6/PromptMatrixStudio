using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static partial class TrainingSaveChecks
{
    static readonly string[] Staff={"a","b","c","d","e"};
    static readonly string[] Guests={"one","two","three","four"};
    static readonly string[] Types={"A","B"};
    static readonly string Fingerprint=new string('c',64);
    static int format=8, length=18;
    static Func<ICustomerDay> customers = null;
    static Func<BusinessSave,string> customerState = b => "";
    static string root;
    static int checks,restores;

    static void Check(bool ok,string name)
    {
        if(!ok) throw new Exception(name);
        checks++;
    }

    static void Reject<T>(Action attempt) where T:Exception
    {
        try { attempt(); }
        catch(T) { checks++; return; }
        throw new Exception("Expected "+typeof(T).Name);
    }

    static BusinessSave Load(Guid id,int version=0) =>
        new BusinessSave(root,StudioStorage.ResolveDataFile,Fingerprint,id,
            (seed,seats,cap)=>new ManualFloor(Staff,Guests,(s,g,i,n)=>
                new NormalPlaySessionV3(Types,i,true,n,(t,a,r)=>true,
                    (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","line","text")),
                seed,seats,capacity:cap,interactions:Types),version!=0,
            Guests,version!=0?(uint?)42:null,version!=0?Staff.Take(4):null,version>=6,version>=7,version>=8,
            version>=8?new Dictionary<string,StaffTalent>{{"a",StaffTalent.Speed},{"e",StaffTalent.Generalist}}:null,
            customerFactory:version>=9 || version==0 ? customers : null, newCampaigns:version>=10, newGoals:version==11);

    static string State(BusinessSave b)
    {
        string Skill(StaffAbility a)=>$"{a.Level}.{a.Points}";
        string Person(string id)
        {
            var g=b.TrainingOf(id);
            return $"{id}/{g.Talent}/{g.Policy}/{b.PlannedTraining(id)}/{g.LastSettledDay}/{g.SpeedCredit}/"+
                $"{Skill(g.Service)}/{Skill(g.Speed)}/{Skill(g.Stamina)}";
        }
        return customerState(b)+$"{b.Generation}/{b.Balance}/{b.Policy}/{b.Phase}/{b.Floor?.Time}/{b.Floor?.ExtraActions}/"+
            string.Join(";",Staff.Select(Person))+"|"+string.Join(";",b.History.Select(d=>
                $"{d.Day}/{d.Closing}/{d.ExtraActions}/{d.Sales}/{d.Policy}/{d.Visits.Sum(v=>v.Satisfaction)}"));
    }

    static BusinessSave Resume(BusinessSave b)
    {
        var copy=Load(b.Id);
        Check(copy.UsesTraining && copy.RuleVersion==format && State(b)==State(copy),"replay "+b.Phase);
        if(b.Floor!=null)
            Check(copy.Floor.Visits.Select(v=>(v.Id,v.Status,v.Employee,v.Phase,v.Intervening))
                .SequenceEqual(b.Floor.Visits.Select(v=>(v.Id,v.Status,v.Employee,v.Phase,v.Intervening))),"visits");
        restores++;
        return copy;
    }

    static void Locked(BusinessSave b,Action attempt)
    {
        string state=State(b);
        using(var gate=new FileStream(b.PathName+".lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            Reject<IOException>(attempt);
        Check(state==State(b) && !b.ReloadRequired,"transaction");
    }

    static BusinessSave Play(bool restart)
    {
        var b=Load(Guid.NewGuid(),format);
        Check(b.TrainingOf("e").Talent==StaffTalent.Generalist,"candidate");
        var initial=b.Suggest(StaffingPolicy.Forecast,4).Schedule;
        Locked(b,()=>b.SaveDraft(b.Generation,4,initial,Equipment.None,trainingId:"a",trainingPolicy:TrainingPolicy.Speed));
        Check(b.Draft==null && b.PlannedTraining("a")==TrainingPolicy.Balanced,"atomic training draft");
        Reject<InvalidDataException>(()=>b.SaveDraft(b.Generation,4,initial,Equipment.None,trainingId:"e",trainingPolicy:TrainingPolicy.Speed));
        Locked(b,()=>b.SaveTraining(b.Generation,"a",TrainingPolicy.Speed));
        b.SaveTraining(b.Generation,"a",TrainingPolicy.Speed);
        if(restart) b=Resume(b);
        Check(b.Draft==null && b.PlannedTraining("a")==TrainingPolicy.Speed,"training only");
        string resting=null;
        for(int day=1;day<=length;day++)
        {
            var buy=day==2?Equipment.WaitingArea:day==5?Equipment.Comfort|Equipment.FifthSeat|Equipment.RestRoom:Equipment.None;
            var advice=b.Suggest(StaffingPolicy.Forecast,4,buy,day==3?new[]{"e"}:null);
            var plan=advice.Schedule;
            if(b.UsesCustomers)
            {
                if(day==6) resting=Guests.Select(b.Opening.Preferred).First(id=>id!=null);
                if(day>=6 && day<=17)
                    plan=advice.Edit(new Dictionary<string,ShiftKind>{{resting,ShiftKind.Off}});
            }
            b.SaveDraft(b.Generation,4,plan,buy);
            if(day==3)
            {
                b.SaveTraining(b.Generation,"e",TrainingPolicy.Stamina);
                b.SaveDraft(b.Generation,4,b.Suggest(StaffingPolicy.Forecast,4).Schedule);
                Check(b.PlannedTraining("e")==TrainingPolicy.Balanced,"removed hire");
                b.SaveDraft(b.Generation,4,plan);
                b.SaveTraining(b.Generation,"e",TrainingPolicy.Stamina);
            }
            b.SaveTraining(b.Generation,"b",(TrainingPolicy)(day%4));
            b.SavePolicy(b.Generation,(ServicePolicy)(day%3));
            if(restart) b=Resume(b);
            if(day==3) Locked(b,()=>b.OpenDraft(b.Generation));
            b.OpenDraft(b.Generation);
            if(restart) b=Resume(b);
            Check(b.TrainingOf("a").Policy==TrainingPolicy.Speed && b.TrainingOf("b").Policy==(TrainingPolicy)(day%4),"selection");
            if(day>=3) Check(b.TrainingOf("e").Policy==TrainingPolicy.Stamina,"hire");
            Reject<InvalidDataException>(()=>b.SaveTraining(b.Generation,"b",TrainingPolicy.Speed));
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"mode");
            while(!b.Floor.Finished)
            {
                int before=b.Floor.ExtraActions;
                Check(b.Floor.Advance(b.Floor.Revision),"step");
                if(restart && (b.Floor.ExtraActions>before || b.Floor.Time==6 || b.Floor.Finished))
                    b=Resume(b);
            }
            if(day==5) Locked(b,()=>b.Close(b.Generation));
            b.Close(b.Generation);
            if(restart) b=Resume(b);
            var snapshot=State(b);
            b.Close(b.Generation);
            Check(snapshot==State(b),"duplicate");
            b.PrepareNext(b.Generation);
            if(restart) b=Resume(b);
        }
        Check(b.History.Sum(d=>d.ExtraActions)>0 && b.TrainingOf("a").Speed.Level>20,"earned");
        return b;
    }

    static void Intervention()
    {
        var b=Load(Guid.NewGuid(),format);
        b.SaveDraft(b.Generation,4,b.Suggest(StaffingPolicy.Forecast,4).Schedule,policy:ServicePolicy.UnitPrice);
        b=Resume(b);
        b.OpenDraft(b.Generation);
        var f=b.Floor;
        Check(f.ChangeMode(f.Revision,ServiceMode.SemiAutomatic) && f.Advance(f.Revision),"semi");
        var v=f.Queue.First();
        var a=f.Recommend(v.Id);
        Check(f.Seat(f.Revision,v.Id,1,a.Employee,a.Initial) && f.Intervene(f.Revision,v.Id),"take over");
        b=Resume(b);
        f=b.Floor;
        Check(f.Reserve(f.Revision,v.Id,NormalPlayRulesV2.Direct) && f.Advance(f.Revision,true),"manual");
        b=Resume(b);
        f=b.Floor;
        Check(f.Read(f.Revision,v.Id) && f.Intervene(f.Revision,v.Id,false),"release");
        b=Resume(b);
        f=b.Floor;
        Check(f.Advance(f.Revision,true) && f.Visits[0].State.LastAction==NormalPlayRulesV2.Match,"resume price");
        Resume(b);
    }

    // Corrupt the canonical fields while keeping the storage envelope valid.
    static void ReplayDamage()
    {
        var b=Load(Guid.NewGuid(),format);
        b.Open(b.Generation,4,schedule:b.Suggest(StaffingPolicy.Forecast,4).Schedule);
        var f=b.Floor;
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic),"auto");
        while(!f.Finished) Check(f.Advance(f.Revision),"step");
        void Flip(int offset)
        {
            var file=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id);
            var original=file.Load();
            var bad=(byte[])original.Clone();
            bad[offset<0?bad.Length+offset:offset]^=1;
            file.Write(bad);
            Reject<InvalidDataException>(()=>Load(b.Id));
            Check(file.Load().SequenceEqual(bad),"reject replay mismatch");
            file.Write(original);
            b=Resume(b);
        }
        // Finished automatic floor ends with mode + policy version, no occupied seats.
        Flip(-6);
        var d=b.Close(b.Generation);
        var bytes=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id).Load();
        int firstVisit=bytes.AsSpan().LastIndexOf(d.Visits.First().Id.ToByteArray());
        Check(firstVisit>8,"visit record");
        // Final ability remainder immediately precedes the daily visit count.
        Flip(firstVisit-5);
    }

    static void Damage()
    {
        var b=Load(Guid.NewGuid(),format);
        var stale=Load(b.Id);
        Reject<InvalidDataException>(()=>b.SaveTraining(b.Generation,"e",TrainingPolicy.Speed));
        Reject<InvalidDataException>(()=>b.SaveTraining(b.Generation,"a",(TrainingPolicy)255));
        b.SaveTraining(b.Generation,"a",TrainingPolicy.Speed);
        Reject<IOException>(()=>stale.SaveTraining(stale.Generation,"b",TrainingPolicy.Service));
        var file=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id);
        var bytes=file.Load();
        var bad=(byte[])bytes.Clone();
        bad[bad.Length-Staff.Length]=254;
        file.Write(bad);
        Reject<InvalidDataException>(()=>Load(b.Id));
        Check(file.Load().SequenceEqual(bad),"unchanged");
        file.Write(bytes);
        File.WriteAllBytes(b.PathName,new byte[]{0});
        Check(!string.IsNullOrEmpty(Resume(b).Notice),"mirror");
    }

    public static string Run(string directory)
    {
        root=directory;
        foreach(int version in new[]{5,6,7})
        {
            var b=Load(Guid.NewGuid(),version);
            Reject<InvalidDataException>(()=>b.SaveTraining(b.Generation,"a",TrainingPolicy.Service));
            b.Open(b.Generation,4,schedule:b.Suggest(StaffingPolicy.Forecast,4).Schedule);
            b=Load(b.Id);
            Check(!b.UsesTraining && !b.Floor.UsesTraining && b.RuleVersion==version,"legacy");
        }
        Damage();
        Intervention();
        ReplayDamage();
        var original=Play(false);
        var resumed=Play(true);
        Check(State(original)==State(resumed),"continuous");
        return $"PASS {checks} checks, {restores} restores, {resumed.History.Count} days, {resumed.History.Sum(d=>d.ExtraActions)} extra actions, balance={resumed.Balance}";
    }
}

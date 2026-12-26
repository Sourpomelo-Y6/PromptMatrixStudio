using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class PolicySaveChecks
{
    static readonly string[] Staff = { "a", "b", "c", "d", "e" };
    static readonly string[] Guests = { "one", "two", "three", "four" };
    static readonly string[] Types = { "A", "B" };
    static readonly string Fingerprint = new string('b',64);
    static string root;
    static int checks, restores;

    static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static void Reject<T>(Action attempt) where T:Exception
    {
        try { attempt(); }
        catch (T) { checks++; return; }
        throw new Exception("Expected "+typeof(T).Name);
    }

    static BusinessSave Load(Guid id,int version=0) =>
        new BusinessSave(root,StudioStorage.ResolveDataFile,Fingerprint,id,
            (seed,seats,cap)=>new ManualFloor(Staff,Guests,(s,g,i,n)=>
                new NormalPlaySessionV3(Types,i,true,n,(t,a,r)=>true,
                    (a,b,c,d)=>new NormalPlayAsset(a+b+c+d,"mock.png","台詞","描写")),
                seed,seats,capacity:cap,interactions:Types),version!=0,
            Guests,version!=0?(uint?)42:null,version!=0?Staff.Take(4):null,version>=6,version==7);

    static string State(BusinessSave b) =>
        $"{b.Generation}/{b.Phase}/{b.Policy}/{b.Balance}/{b.Owned}/{b.DraftSeats}/{b.DraftPurchases}/"+
        $"{b.CurrentPlan.Day}/{string.Join(",",b.CurrentPlan.Guests)}/"+
        string.Join(";",b.History.Select(d=>
            $"{d.Day}/{d.Policy}/{d.Sales}/{d.Expenses}/{d.Closing}/{d.Costs.Purchased}/"+
            string.Join(",",d.NextFatigue.OrderBy(x=>x.Key))+"/"+
            string.Join(",",d.Visits.Select(v=>$"{v.Guest}:{v.Employee}:{v.Status}:{v.Paid}:{v.Satisfaction}:{v.WaitReasons}"))));

    static BusinessSave Resume(BusinessSave b)
    {
        var c=Load(b.Id);
        Check(c.UsesPolicies && c.UsesEquipment && c.UsesStaffing && c.RuleVersion==7,"format");
        Check(State(c)==State(b),"replay "+b.Phase);
        Check((b.Draft==null)==(c.Draft==null) && b.DraftDeferred==c.DraftDeferred,"draft");
        if(b.Floor!=null)
        {
            var f=b.Floor;
            var g=c.Floor;
            Check(g.Policy==b.Policy && g.Mode==f.Mode && g.Time==f.Time && g.Sales==f.Sales &&
                g.SeatCount==f.SeatCount && g.Generation==f.Generation,"floor");
            Check(f.Visits.Select(v=>(v.Id,v.Status,v.Employee,v.Intervening,v.Phase,v.State?.LastAction))
                .SequenceEqual(g.Visits.Select(v=>(v.Id,v.Status,v.Employee,v.Intervening,v.Phase,v.State?.LastAction))),"visits");
        }
        restores++;
        return c;
    }

    static void Locked(BusinessSave b, Action attempt)
    {
        var before=State(b);
        using(var gate=new FileStream(b.PathName+".lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            Reject<IOException>(attempt);
        Check(State(b)==before && !b.ReloadRequired,"failed write not published");
    }

    static BusinessSave Play(bool restart)
    {
        var b=Load(Guid.NewGuid(),7);
        Check(b.Policy==ServicePolicy.Standard,"default");
        for(int day=1;day<=12;day++)
        {
            var policy=(ServicePolicy)(day%3);
            var buy=day==2?Equipment.WaitingArea:day==5?Equipment.Comfort|Equipment.FifthSeat|Equipment.RestRoom:Equipment.None;
            var plan=b.Suggest(StaffingPolicy.Forecast,4,buy,day==3?new[]{"e"}:null).Schedule;
            if(day==1) Locked(b,()=>b.SavePolicy(b.Generation,policy));
            b.SavePolicy(b.Generation,policy);
            if(restart) b=Resume(b);
            Check(b.Policy==policy && b.Draft==null && b.Plans.Count==day,"selection alone");
            if(day==1) b.Open(b.Generation,4,schedule:plan);
            else
            {
                b.SaveDraft(b.Generation,4,plan,buy,policy:ServicePolicy.Standard);
                b.SavePolicy(b.Generation,policy);
                if(restart) b=Resume(b);
                Check(b.DraftPurchases==buy && b.Policy==policy && b.Draft!=null,"edit preserves draft");
                b.SaveDraft(b.Generation,4,b.Draft,buy);
                Check(b.Policy==policy,"edit preserves policy");
                b.OpenDraft(b.Generation);
            }
            if(restart) b=Resume(b);
            Check(b.Floor.Policy==policy && b.Draft==null && b.Floor.SeatCount==(day>=5?5:4),"open");
            Reject<InvalidDataException>(()=>b.SavePolicy(b.Generation,policy));
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"automatic");
            while(!b.Floor.Finished)
            {
                Check(b.Floor.Advance(b.Floor.Revision),"advance");
                if(restart && (day==1 || b.Floor.Time==6 || b.Floor.Finished)) b=Resume(b);
            }
            long balance=b.Balance;
            if(day==5) Locked(b,()=>b.Close(b.Generation));
            var result=b.Close(b.Generation);
            if(restart) b=Resume(b);
            long gen=b.Generation;
            Check(b.Close(gen).Policy==policy && b.Generation==gen && b.History.Count==day &&
                b.Balance==balance+result.Net,"post once");
            Reject<InvalidDataException>(()=>b.SavePolicy(b.Generation,policy));
            b.PrepareNext(b.Generation);
            if(restart) b=Resume(b);
            Check(b.Policy==policy && b.CurrentPlan.Day==day+1,"carry");
        }
        Check(b.History.Sum(d=>d.Costs.Purchase)==6100,"equipment once");
        return b;
    }

    static void Intervention()
    {
        var b=Load(Guid.NewGuid(),7);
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

    static void Damage()
    {
        var b=Load(Guid.NewGuid(),7);
        var stale=Load(b.Id);
        Reject<InvalidDataException>(()=>b.SavePolicy(b.Generation,(ServicePolicy)255));
        b.SavePolicy(b.Generation,ServicePolicy.UnitPrice);
        Reject<IOException>(()=>stale.SavePolicy(stale.Generation,ServicePolicy.Turnover));
        Reject<IOException>(()=>b.SavePolicy(b.Generation-1,ServicePolicy.Standard));
        b=Resume(b);
        void Corrupt(bool draft)
        {
            var file=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,b.Id);
            var bytes=file.Load();
            int offset=bytes.Length-5;
            if(!draft)
            {
                // Header, initial block, roster and edit count, then day and equipment.
                using var r=new BinaryReader(new MemoryStream(bytes));
                Check(r.ReadInt32()==7 && r.ReadString()==Fingerprint,"header");
                r.BaseStream.Position+=16+8+1+8+4+4+4+4+4+14+8;
                int count=r.ReadInt32();
                Check(count==Staff.Length,"roster");
                for(int i=0;i<count;i++) r.ReadString();
                r.BaseStream.Position+=count+8+4+1;
                offset=(int)r.BaseStream.Position;
            }
            Check(bytes[offset]==(byte)ServicePolicy.UnitPrice,"policy location");
            foreach(byte value in draft?new byte[]{255}:new byte[]{255,0})
            {
                var bad=(byte[])bytes.Clone();
                bad[offset]=value;
                file.Write(bad);
                Reject<InvalidDataException>(()=>Load(b.Id));
                Check(file.Load().SequenceEqual(bad),"no rewrite");
            }
            file.Write(bytes);
            b=Resume(b);
        }
        Corrupt(true);
        b.Open(b.Generation,4,schedule:b.Suggest(StaffingPolicy.Forecast,4).Schedule);
        var f=b.Floor;
        Check(f.ChangeMode(f.Revision,ServiceMode.Automatic) && f.Advance(f.Revision) && f.Advance(f.Revision),"start");
        Corrupt(false);
        File.WriteAllBytes(b.PathName,new byte[]{0});
        Check(!string.IsNullOrEmpty(Resume(b).Notice),"mirror");
    }

    public static string Run(string directory)
    {
        root=directory;
        foreach(int version in new[]{5,6})
        {
            var b=Load(Guid.NewGuid(),version);
            var plan=b.Suggest(StaffingPolicy.Forecast,4).Schedule;
            Reject<InvalidDataException>(()=>b.SavePolicy(b.Generation,ServicePolicy.Turnover));
            Reject<InvalidDataException>(()=>b.SaveDraft(b.Generation,4,plan,policy:ServicePolicy.UnitPrice));
            b.SaveDraft(b.Generation,4,plan);
            b=Load(b.Id);
            b.OpenDraft(b.Generation);
            b=Load(b.Id);
            Check(b.RuleVersion==version && !b.UsesPolicies && b.Floor.Policy==ServicePolicy.Standard,"legacy");
        }
        Damage();
        Intervention();
        var continuous=Play(false);
        var resumed=Play(true);
        Check(State(continuous)==State(resumed),"continuous vs restart");
        return $"PASS {checks} checks, {restores} restores, {resumed.History.Count} days, balance={resumed.Balance}";
    }
}

using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static class ArrivalSaveChecks
{
    private static string root;
    private static readonly string fp = new string('b',64);
    private static readonly string[] guests = { "guest1", "guest2" };
    private static int checks, resumes;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static ManualFloor Factory(uint seed, int seats, int capacity) =>
        new ManualFloor(new[] { "a", "b", "c", "d" }, guests,
            (s,g,i,n) => new NormalPlaySessionV3(new[] { "A" }, i, true, n,
                (a,b,c) => true, (a,b,c,d) => new NormalPlayAsset("mock","mock.png","台詞","描写")),
            seed, seats, capacity: capacity, interactions: new[] { "A" });

    private static BusinessSave Load(Guid id, bool create=false, uint? seed=null) =>
        new BusinessSave(root,StudioStorage.ResolveDataFile,fp,id,Factory,create,guests,seed);
    private static FloorStorage Store(Guid id) =>
        new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),fp,id);

    private static string Plan(ArrivalPlan p) =>
        $"{p.Day}/{p.Kind}/{p.Outlook}/{p.RegularBand}/{p.PreferenceOverlap}/" +
        string.Join(",",p.Times) + "/" + string.Join(",",p.Guests);
    private static string Snapshot(BusinessSave b) =>
        $"{b.Generation}/{b.Phase}/{b.Balance}/{b.PurchaseDay}/{b.Floor?.Time}/" +
        string.Join(";",b.Plans.Select(Plan)) + "/" +
        string.Join(";",b.History.SelectMany(d=>d.Visits)
            .Select(v=>$"{v.Guest},{v.Employee},{v.Paid},{v.Satisfaction},{v.Status},{v.PreferredEmployee}"));

    private static BusinessSave Resume(BusinessSave b)
    {
        var copy=Load(b.Id);
        Check(Snapshot(b)==Snapshot(copy) && copy.RuleVersion==4, "resume");
        Check(b.History.SelectMany(d=>d.Visits).Select(v=>v.Id)
            .SequenceEqual(copy.History.SelectMany(d=>d.Visits).Select(v=>v.Id)), "visit ids");
        resumes++;
        return copy;
    }

    private static void Finish(BusinessSave b)
    {
        for(int i=0;!b.Floor.Finished && i<60;i++)
            Check(b.Floor.Advance(b.Floor.Revision),b.Floor.Error);
        Check(b.Floor.Finished,"finish");
        b.Close(b.Generation);
    }

    private static BusinessSave Play(bool reload)
    {
        var b=Load(Guid.NewGuid(),true,42u);
        var block=new ArrivalBlock(42u);
        for(int day=1;day<=11;day++)
        {
            Check(b.CurrentPlan.Day==day && b.Plans.Count==day,"day");
            if(day==11) block=block.Next();
            Check(Plan(b.CurrentPlan)==Plan(block.Plan(b.Opening,guests,b.History)), "weighted forecast");
            var forecast=Plan(b.CurrentPlan);
            if(day==1) Check(b.Quote(true).Total==850 && b.PurchaseDay==null,"quote only");
            if(reload) b=Resume(b);
            b.Open(b.Generation,4,day==2);
            if(reload) b=Resume(b);
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"mode");
            if(reload) b=Resume(b);
            Check(b.Floor.Advance(b.Floor.Revision),"first arrivals");
            if(reload) b=Resume(b);
            Check(b.Floor.Advance(b.Floor.Revision),"second arrivals");
            if(reload) b=Resume(b);
            Finish(b);
            Check(b.Floor.Visits.Select(v=>v.Arrival).SequenceEqual(b.CurrentPlan.Times) &&
                b.Floor.Visits.Select(v=>v.Guest).SequenceEqual(b.CurrentPlan.Guests),"actual visits");
            if(reload) b=Resume(b);
            Check(Plan(b.CurrentPlan)==forecast && b.PurchaseDay==(day==1 ? (int?)null : 2),"posted");
            if(day==11) break;
            var stale=reload && day==10 ? Load(b.Id) : null;
            b.PrepareNext(b.Generation);
            if(stale!=null)
            {
                try { stale.PrepareNext(stale.Generation); throw new Exception("stale"); }
                catch(IOException) { Check(stale.ReloadRequired && stale.Plans.Count==10,"rollback"); }
            }
        }
        return b;
    }

    private static void Damage()
    {
        var b=Load(Guid.NewGuid(),true,42u);
        b.Open(b.Generation,4);
        Check(b.Floor.Advance(b.Floor.Revision),"partial");
        var store=Store(b.Id);
        var bytes=store.Load();
        using var r=new BinaryReader(new MemoryStream(bytes));
        Check(r.ReadInt32()==4 && r.ReadString()==fp,"header");
        r.ReadBytes(16+8+1+8+4+4);
        int rule=(int)r.BaseStream.Position;
        Check(r.ReadInt32()==4 && r.ReadInt32()==1 && r.ReadUInt32()==42,"rule/seed");
        int block=(int)r.BaseStream.Position;
        r.ReadBytes(14+8+12);
        int plan=(int)r.BaseStream.Position;
        Check(r.ReadInt32()==1 && r.ReadByte()==0 && r.ReadInt32()==8,"normal");
        for(int i=0;i<7;i++) { r.ReadInt32(); r.ReadString(); }
        int future=(int)r.BaseStream.Position;
        Check(r.ReadInt32()==16 && r.ReadString()==b.CurrentPlan.Guests[7],"future");
        foreach(int offset in new[]{rule,block+13,plan,plan+4,plan+5,future,future+10})
        {
            var bad=(byte[])bytes.Clone();
            if (offset == future+10) bad[offset] = (byte)(bad[offset] == '1' ? '2' : '1');
            else bad[offset]^=1;
            store.Write(bad);
            try { Load(b.Id); throw new Exception("accepted "+offset); }
            catch(InvalidDataException) { Check(store.Load().SequenceEqual(bad),"unchanged"); }
        }
        store.Write(bytes);
        File.WriteAllBytes(b.PathName,new byte[]{0});
        var recovered=Resume(b);
        Check(!string.IsNullOrEmpty(recovered.Notice),"mirror");
        File.WriteAllBytes(store.Mirror,new byte[]{0});
        try { Load(b.Id); throw new Exception("both"); }
        catch(InvalidDataException) { Check(true,"both rejected"); }
    }

    private static void Legacy(int version)
    {
        var id=Guid.NewGuid();
        if(version==3) Load(id,true);
        else
        {
            var store=Store(id);
            store.Load();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(1); w.Write(fp); w.Write(id.ToByteArray()); w.Write(1L);
            w.Write((byte)BusinessPhase.Preparing); w.Write(1000L); w.Write(0);
            store.Write(stream.ToArray());
        }
        var b=Load(id);
        b.Open(b.Generation,4,version==2);
        b=Load(id);
        Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"old mode");
        Finish(b);
        b=Load(id);
        b.PrepareNext(b.Generation);
        b=Load(id);
        b.Open(b.Generation,4);
        b=Load(id);
        Check(BitConverter.ToInt32(Store(id).Load(),0)==version && b.CurrentPlan==null &&
            b.RuleVersion==(version==3 ? 3 : 0) && b.History.Single().Visits.Count==8 &&
            b.PurchaseDay==(version==2 ? 1 : (int?)null),"legacy "+version);
    }

    public static string Run(string directory)
    {
        root=directory;
        Damage();
        for(int i=1;i<=3;i++) Legacy(i);
        var continuous=Play(false);
        var resumed=Play(true);
        Check(Snapshot(continuous)==Snapshot(resumed),"continuous");
        return $"PASS {checks} checks, {resumes} restores, 11 days x 2, visits={resumed.History.Sum(d=>d.Visits.Count)}, balance={resumed.Balance}";
    }
}

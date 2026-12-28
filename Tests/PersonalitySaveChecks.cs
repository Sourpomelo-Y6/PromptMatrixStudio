using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;

public static partial class TrainingSaveChecks
{
    static readonly string[] Skills={"start","focus","welcome","comfort","backup"};

    static PersonalityRoster Mixed() => new PersonalityRoster(Staff.Select((s,i)=>
        (s,"bright",i%2==0?"early":"late",Skills[i])));

    static BusinessSave Career(Guid id,PersonalityRoster roster,bool create=false,string fingerprint=null) =>
        new BusinessSave(root,StudioStorage.ResolveDataFile,fingerprint??Fingerprint,id,
            (seed,seats,cap)=>new ManualFloor(Staff,Guests,(e,g,i,n)=>
                Session(n,default,initial:i),seed,seats,capacity:cap,interactions:Types),
            create,Guests,create?(uint?)42:null,create?Staff.Take(4):null,create,create,create,
            customerFactory:()=>Profiles(),newCampaigns:create,newGoals:create,newPersonality:create,
            personalityRoster:roster);

    static string Detail(ManualFloor f)
    {
        string Entry(PlayEntryV3 t)
        {
            var a=t.Action;
            var e=t.Personality;
            return $"{t.To}/{t.After.Seed}/{a?.ActionId}/{a?.ReactionId}/{a?.Roll}/{a?.OpenRoll}/"+
                $"{e?.StyleDelta}/{e?.ActivatedSkill}/{e?.SkillDelta}/{e?.Transfer}/{e?.SkillApplied}";
        }
        return $"{f.Time}:{f.Sales}:"+string.Join(";",f.Visits.Select(v=>
            $"{v.Number}/{v.Guest}/{v.Employee}/{v.Status}/{v.Phase}/{v.Score?.Total}/{v.Paid}/"+
            (v.History==null?"":string.Join(",",v.History.Select(Entry)))));
    }

    static void Prepare(BusinessSave b,int day)
    {
        var advice=b.Suggest(StaffingPolicy.Forecast,4,Equipment.None,day==2?new[]{"e"}:null);
        b.SaveDraft(b.Generation,4,advice.Schedule);
        b.OpenDraft(b.Generation);
        Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"mode");
    }

    static string Journey(int days,bool restart,string skill=null)
    {
        var roster=skill==null?Mixed():Roster(skill);
        var b=Career(Guid.NewGuid(),roster,true);
        var log=new System.Text.StringBuilder();
        var counts=new Dictionary<string,int>();
        for(int day=1;day<=days;day++)
        {
            if(restart) b=Career(b.Id,roster);
            Prepare(b,day);
            while(!b.Floor.Finished)
            {
                if(restart && skill!=null)
                {
                    var before=Detail(b.Floor);
                    b=Career(b.Id,roster);
                    Check(Detail(b.Floor)==before,"before step "+skill);
                }
                Check(b.Floor.Advance(b.Floor.Revision),"step");
                if(restart && skill!=null)
                {
                    var after=Detail(b.Floor);
                    b=Career(b.Id,roster);
                    Check(Detail(b.Floor)==after,"after step "+skill);
                }
            }
            log.AppendLine(Detail(b.Floor));
            foreach(var v in b.Floor.Visits.Where(v=>v.History!=null))
            {
                var fired=v.History.Select(t=>t.Personality?.ActivatedSkill).Where(id=>id!=null).ToArray();
                Check(fired.Length<=1,"duplicate trigger");
                if(fired.Length==1)
                {
                    counts.TryGetValue(fired[0],out int n);
                    counts[fired[0]]=n+1;
                }
            }
            b.Close(b.Generation);
            log.AppendLine($"{b.Balance}/{b.History.Last().Sales}/{b.History.Last().Net}");
            if(day<days) b.PrepareNext(b.Generation);
        }
        if(skill!=null) Check(counts.ContainsKey(skill),"no activation for "+skill);
        var copy=Career(b.Id,roster);
        string Summary(BusinessSave game)=>State(game)+CustomerState(game)+GoalState(game);
        Check(Summary(copy)==Summary(b),"posted replay");
        log.Append(Summary(copy));
        File.AppendAllText(Path.Combine(root,"runs.txt"),
            $"{days} days restart={restart} {skill??"mixed"} {b.Balance} yen {new FileInfo(b.PathName).Length} bytes "+
            string.Join(" ",counts.Select(c=>c.Key+"="+c.Value))+Environment.NewLine);
        return log.ToString();
    }

    static int Locate(byte[] data,byte[] part)
    {
        int position=data.AsSpan().IndexOf(part);
        Check(position>=0,"missing data block");
        return position;
    }

    static void DamageAndRecovery()
    {
        var id=Guid.NewGuid();
        var profiles=Mixed();
        var live=Career(id,profiles,true);
        var store=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,id);
        var bytes=store.Load();
        var definition=Convert.FromBase64String(profiles.Encoded);
        int position=Locate(bytes,definition);
        int field(string value)=>position+Locate(definition,System.Text.Encoding.UTF8.GetBytes(value));
        // The pre-19-F format encoded the hire price immediately after the arrival block.
        var provisional=bytes.Take(position-4).Concat(bytes.Skip(position+definition.Length)).ToArray();
        store.Write(provisional);
        var upgraded=Career(id,profiles);
        Check(upgraded.Generation==live.Generation && store.Load().SequenceEqual(provisional),"no implicit write");
        upgraded.SaveTraining(upgraded.Generation,"a",TrainingPolicy.Speed);
        bytes=store.Load();
        position=Locate(bytes,definition);
        Check(upgraded.Generation==live.Generation+1,"upgrade on explicit save");
        foreach(int offset in new[]{position-1,position,position+4,position+9,field("bright"),field("early"),
            field("start"),field("backup"),5})
        {
            var bad=(byte[])bytes.Clone();
            bad[offset]^=1;
            store.Write(bad);
            Reject<InvalidDataException>(()=>Career(id,profiles));
            Check(store.Load().SequenceEqual(bad),"rejection does not rewrite");
        }
        store.Write(bytes);
        Reject<InvalidDataException>(()=>Career(id,null));
        Reject<InvalidDataException>(()=>Career(id,Roster("comfort")));
        Reject<InvalidDataException>(()=>new PersonalityRoster(new[]{("a","bright","early","bad")}));
        Reject<InvalidDataException>(()=>new PersonalityRoster(new[]{("a","bright","early","start"),("a","quiet","late","focus")}));
        var reordered=new PersonalityRoster(Staff.Select((s,i)=>(s,"bright",i%2==0?"early":"late",Skills[i])).Reverse());
        Check(Career(id,reordered).Generation==upgraded.Generation,"canonical ID order");
        File.WriteAllBytes(live.PathName,new byte[]{0});
        var recovered=Career(id,profiles);
        Check(!string.IsNullOrEmpty(recovered.Notice) && recovered.Generation==upgraded.Generation,"same generation mirror");
        var stale=Career(id,profiles);
        recovered.SaveTraining(recovered.Generation,"a",TrainingPolicy.Service);
        Reject<IOException>(()=>stale.SaveTraining(stale.Generation,"b",TrainingPolicy.Speed));
        Check(Career(id,profiles).Generation==recovered.Generation,"stale write");
        File.WriteAllBytes(live.PathName,new byte[]{0});
        File.WriteAllBytes(live.PathName+".bak",new byte[]{0});
        Reject<InvalidDataException>(()=>Career(id,profiles));
    }

    static void FloorDamage()
    {
        var path=Path.Combine(root,"standalone");
        ManualFloor Make(PersonalityRoster profiles)=>new ManualFloor(Staff,Guests,(e,g,i,n)=>
            Session(n,default,initial:i),42,interactions:Types){UsesPersonality=true,Profiles=profiles};
        var live=Make(Roster("start"));
        live.Attach(new FloorStorage(path,Fingerprint));
        Check(live.ChangeMode(live.Revision,ServiceMode.Automatic),"auto");
        for(int i=0;i<4;i++) Check(live.Advance(live.Revision),"advance");
        Reject<InvalidDataException>(()=>Make(Roster("focus")).Attach(new FloorStorage(path,Fingerprint)));
        var store=new FloorStorage(path,Fingerprint);
        var bytes=store.Load();
        int profile=Locate(bytes,Convert.FromBase64String(Roster("start").Encoded));
        foreach(int at in new[]{profile,profile+9,bytes.Length-1})
        {
            var bad=(byte[])bytes.Clone();
            bad[at]^=1;
            store.Write(bad);
            Reject<InvalidDataException>(()=>Make(Roster("start")).Attach(new FloorStorage(path,Fingerprint)));
            Check(store.Load().SequenceEqual(bad),"standalone unchanged");
        }
        store.Write(bytes);
        var valid=Make(Roster("start"));
        valid.Attach(new FloorStorage(path,Fingerprint));
        Check(Detail(valid)==Detail(live),"standalone resume");
    }

    // Use copies of the 19-E test harness saves only; never modify its original run.
    public static string VerifyPrior(string directory,string oldRun)
    {
        root=directory;
        var source=Path.Combine(oldRun,"Businesses",Fingerprint);
        var dest=Path.Combine(directory,"Businesses",Fingerprint);
        Directory.CreateDirectory(dest);
        var files=Directory.GetFiles(source,"*.business").OrderBy(File.GetCreationTimeUtc).ToArray();
        Check(files.Length==4,"expected the four original 19-E business fixtures");
        for(int i=0;i<files.Length;i++)
        {
            var id=Guid.ParseExact(Path.GetFileNameWithoutExtension(files[i]),"N");
            foreach(var suffix in new[]{"",".bak",".lock"})
                File.Copy(files[i]+suffix,Path.Combine(dest,Path.GetFileName(files[i])+suffix));
            var profiles=Roster(new[]{"welcome","welcome","backup","comfort"}[i]);
            var original=File.ReadAllBytes(files[i]);
            var b=Career(id,profiles);
            Check(b.History.Count==8 && b.RuleVersion==(i==0?11:12),"prior replay");
            Check(original.SequenceEqual(File.ReadAllBytes(b.PathName)),"prior not overwritten");
            b.PrepareNext(b.Generation);
            var restored=Career(id,profiles);
            Check(restored.History.Count==8 && restored.Generation==b.Generation &&
                GoalState(restored)==GoalState(b) && restored.Balance==b.Balance,"prior upgrade");
            var raw=new FloorStorage(StudioStorage.ResolveDataFile(Path.Combine(root,"Businesses")),Fingerprint,id).Load();
            Check((raw.AsSpan().IndexOf(Convert.FromBase64String(profiles.Encoded))>=0)==(i!=0),"snapshot gate");
        }
        return $"PASS four 19-E fixtures, {checks} checks";
    }

    public static string VerifyDamage(string directory)
    {
        root=directory;
        DamageAndRecovery();
        FloorDamage();
        return $"PASS damage, migration and recovery: {checks} checks";
    }

    public static string VerifyPersistence(string directory,int days)
    {
        root=directory;
        if(days>0)
        {
            Check(Journey(days,false)==Journey(days,true),"daily replay");
            return $"PASS {days} days x2, {checks} checks";
        }
        foreach(var skill in Skills)
            Check(Journey(8,false,skill)==Journey(8,true,skill),"all actions "+skill);
        return $"PASS all five skills, {checks} checks";
    }
}

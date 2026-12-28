using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;
using static PromptMatrixGame.Rules.NormalPlayRulesV2;

public static partial class TrainingSaveChecks
{
    static NormalPlaySessionV3 Session(uint seed, ServicePersonality profile, Func<bool> fail=null, string initial="A")
        => new NormalPlaySessionV3(Types,initial,true,seed,(i,a,r)=>true,
            (i,a,r,n)=>fail?.Invoke()==true ? null : new NormalPlayAsset(i+a+r+n,"mock.png","line","text"))
            .SetPersonality(profile);

    static PlayEntryV3 Play(NormalPlaySessionV3 s,string action=Match)
    {
        var before=s.Cursor;
        Check(s.TryPlay(before,action)==ActionBlockV2.None,"action");
        Check(s.TryPlay(before,action)==ActionBlockV2.Stale,"stale");
        var e=s.History.Last();
        var expected=PreviewWithLimit(e.Before,action,true,10);
        Check(expected.Roll==e.Action.Roll && expected.ReactionSeed==e.Action.ReactionSeed &&
            e.Action.ReactionId==SelectReaction(e.Action.Weights,e.Action.Roll),"draw");
        Check(s.TryRead(s.Cursor),"read");
        return e;
    }

    static void Switch(NormalPlaySessionV3 s)
    {
        Check(s.TryChoose(s.Cursor) && s.TrySwitch(s.Cursor,"B") && s.TryRead(s.Cursor),"switch");
        Check(s.History.Last().Personality==null,"no switch effect");
    }

    static void CheckWeights()
    {
        foreach(int a in new[]{0,1,2,40,99,100})
        foreach(int b in new[]{0,1,2,20,99,100})
        foreach(int style in new[]{-1,0,1,3})
        foreach(int skill in new[]{0,3,5,6,8})
        {
            int[] raw={a,b,5,14,1,0};
            var effect=new PersonalityEffect(raw,style,"test",skill);
            var w=effect.Weights;
            Check(w.Sum()==raw.Sum() && w.Skip(2).SequenceEqual(raw.Skip(2)) &&
                w.Select((x,i)=>x>=0 && x<=100 && (x==0)==(raw[i]==0)).All(x=>x) &&
                Math.Abs(effect.Transfer)<=8 && raw[0]==a && raw[1]==b,"support");
        }
        var capped=new PersonalityEffect(new[]{40,20,5,14,1,0},3,"comfort",8);
        Check(capped.Transfer==8 && capped.SkillApplied && capped.Weights[1]==28,"combined cap");
        var blocked=new PersonalityEffect(new[]{1,20,5,14,1,0},1,"start",3);
        Check(blocked.Transfer==0 && !blocked.SkillApplied && blocked.ActivatedSkill=="start","limited");
    }

    static void Combinations()
    {
        foreach(string style in new[]{"standard","early","late"})
        foreach(string skill in new[]{"none","start","focus","welcome","comfort","backup"})
        {
            bool fired=false;
            for(uint n=1;n<=64;n++)
            {
                var s=Session(unchecked(n*2654435761u),new ServicePersonality(style,skill,true,true,true));
                bool adverse=false;
                int activations=0;
                while(s.Phase==PlayPhaseV3.Ready)
                {
                    int turn=s.State.Turns+1;
                    bool trigger=skill switch
                    {
                        "start" or "backup"=>turn==1, "focus"=>turn==6, "welcome"=>turn==2,
                        "comfort"=>adverse && activations==0, _=>false
                    };
                    var entry=Play(s);
                    var effect=entry.Personality;
                    int delta=style=="early"?(turn<=5?1:-1):style=="late" && turn>5?3:0;
                    Check((effect?.StyleDelta??0)==delta && effect?.ActivatedSkill==(trigger?skill:null),"profile "+style+skill);
                    if(trigger) { activations++; fired=true; }
                    if(effect==null) Check(entry.Action.Weights.SequenceEqual(Weights(entry.Before,Match)),"legacy");
                    adverse|=entry.Action.ReactionId=="confused" || entry.Action.ReactionId=="refuse";
                }
                Check(activations<=1,"once");
            }
            Check(fired==(skill!="none"),"coverage "+skill);
        }
    }

    static void Boundaries()
    {
        foreach(int turn in new[]{5,6})
        {
            var s=Session(1,new ServicePersonality("late","focus"));
            while(s.State.Turns<turn-1) Play(s);
            Switch(s);
            var e=Play(s);
            Check(e.Personality.Transfer==(turn==5?8:3),"switch boundary");
        }
        var welcome=Session(1,new ServicePersonality("standard","welcome",true));
        Play(welcome);
        Switch(welcome);
        Check(Play(welcome).Personality.SkillDelta==8,"second action");
        foreach(string reaction in new[]{"confused","refuse"})
        {
            var seed=Enumerable.Range(1,20000).Select(i=>(uint)i)
                .First(n=>Preview(Start(true,n),Direct).ReactionId==reaction);
            var s=Session(seed,new ServicePersonality("standard","comfort",false,true));
            Play(s,Direct);
            if(reaction=="confused") Switch(s);
            else Check(s.State.RecoveryOnly && s.CheckAction(Direct)==ActionBlockV2.RecoveryOnly,"recovery only");
            Check(Play(s.ForkForCommit()).Personality.SkillDelta==8,"fork");
            Check(Play(s).Personality.SkillDelta==8,"comfort");
        }
        bool fail=true;
        var retry=Session(42,new ServicePersonality("early","start"),()=>fail);
        var cursor=retry.Cursor;
        Check(retry.TryPlay(cursor,Match)==ActionBlockV2.AssetFailure && retry.State.Seed==42 &&
            retry.Cursor==cursor && retry.History.Count==0,"rollback");
        fail=false;
        Check(Play(retry).Personality.Transfer==4,"retry");
        var solo=Session(1,new ServicePersonality("standard","welcome"));
        Play(solo);
        Check(Play(solo).Personality.SkillDelta==0,"no visit context");
    }

    static PersonalityRoster Roster(string skill) => new PersonalityRoster(Staff.Select(id=>
        (id,"bright","early",skill)));

    static void Floors()
    {
        ManualFloor Make(bool enabled)=>new ManualFloor(Staff,new[]{"one"},(e,g,i,n)=>
            Session(n,new ServicePersonality("early","welcome"),initial:i),42,4,capacity:4,
            schedule:new[]{0,0,0,0},interactions:Types){UsesPersonality=enabled,Profiles=Roster("welcome")};
        var f=Make(true);
        Check(f.Advance(f.Revision),"arrival");
        foreach(int i in new[]{3,2,1,0})
            Check(f.Seat(f.Revision,f.Visits[i].Id,i+1,Staff[i],"A"),"reverse seat");
        for(int step=0;step<2;step++)
        {
            foreach(var v in f.Visits) Check(f.Reserve(f.Revision,v.Id,Match),"reserve");
            Check(f.Advance(f.Revision),"manual");
            foreach(var v in f.Visits) Check(f.Read(f.Revision,v.Id),"manual read");
        }
        Check(f.Visits.Select(v=>v.History[1].Personality.SkillDelta).SequenceEqual(new[]{8,8,8,0}),"arrival order");
        foreach(bool enabled in new[]{false,true})
        {
            var path=Path.Combine(root,enabled?"new":"old");
            var live=Make(enabled);
            live.Attach(new FloorStorage(path,Fingerprint));
            Check(live.ChangeMode(live.Revision,ServiceMode.Automatic),"auto");
            for(int i=0;i<6;i++) Check(live.Advance(live.Revision),"auto step");
            var resumed=Make(true);
            resumed.Attach(new FloorStorage(path,Fingerprint));
            Check(resumed.UsesPersonality==enabled && resumed.Visits[0].History.Count>1 &&
                (resumed.Visits[0].History[0].Personality!=null)==enabled,"floor format");
        }
    }

    static void Business(int version, string skill="welcome")
    {
        var id=Guid.NewGuid();
        BusinessSave Open(bool create)=>new BusinessSave(root,StudioStorage.ResolveDataFile,Fingerprint,id,
            (seed,seats,cap)=>new ManualFloor(Staff,Guests,(e,g,i,n)=>Session(n,
                new ServicePersonality("early",skill),initial:i),seed,seats,capacity:cap,interactions:Types),
            create,Guests,create?(uint?)42:null,create?Staff.Take(4):null,create,create,create,
            customerFactory:()=>Profiles(),newCampaigns:create,newGoals:create,newPersonality:create && version==12,
            personalityRoster:Roster(skill));
        var b=Open(true);
        int fired=0;
        for(int day=1;day<=8;day++)
        {
            var plan=b.Suggest(StaffingPolicy.Forecast,4).Schedule;
            b.SaveDraft(b.Generation,4,plan);
            b.OpenDraft(b.Generation);
            Check(b.Floor.ChangeMode(b.Floor.Revision,ServiceMode.Automatic),"mode");
            while(!b.Floor.Finished)
            {
                Check(b.Floor.Advance(b.Floor.Revision),"business step");
                if(day==1) b=Open(false);
            }
            foreach(var v in b.Floor.Visits.Where(v=>v.History!=null))
            {
                int prior=b.History.Sum(h=>h.Visits.Count(x=>x.Guest==v.Guest))+
                    b.Floor.Visits.Count(x=>x.Guest==v.Guest && x.Number<v.Number);
                var actions=v.History.Where(e=>e.Action!=null).ToArray();
                var morning=((CustomerDay)b.Customers).Morning;
                var preferred=morning.Preferred(v.Guest);
                bool eligible=skill switch
                {
                    "backup"=>actions.Length>0 && preferred!=null && preferred!=v.Employee,
                    "comfort"=>morning.RegularSince(v.Guest).HasValue &&
                        actions.Take(actions.Length-1).Any(e=>e.Action.ReactionId=="refuse" || e.Action.ReactionId=="confused"),
                    _=>prior<3 && actions.Length>=2
                };
                int n=actions.Count(e=>e.Personality?.ActivatedSkill==skill);
                Check(n==(version==12 && eligible?1:0),"visit history "+skill);
                fired+=n;
            }
            b.Close(b.Generation);
            var copy=Open(false);
            Check(copy.RuleVersion==version && copy.UsesGoals && copy.Balance==b.Balance &&
                GoalState(copy)==GoalState(b),"business replay");
            b=copy;
            if(day<8) b.PrepareNext(b.Generation);
        }
        Check((fired>0)==(version==12),"legacy isolation");
    }

    public static string RunPersonality(string directory)
    {
        root=directory;
        CheckWeights();
        Combinations();
        Boundaries();
        Floors();
        Business(11);
        Business(12);
        Business(12,"backup");
        Business(12,"comfort");
        return $"PASS {checks} checks, 18 profiles x 64 seeds, manual/automatic, formats 11/12";
    }
}

using System;
using System.IO;
using UnityEngine;
using PromptMatrixGame;
using PromptMatrixGame.Rules;

public static class Stage19DPlayer
{
    [RuntimeInitializeOnLoadMethod]
    static void Verify()
    {
        try
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath,"../.."));
            var paths = File.ReadAllLines(Path.Combine(root,"paths.txt"));
            if (!Debug.isDebugBuild || paths.Length < 9) throw new Exception("Invalid fixture");
            for(int i=0;i<paths.Length;i++)
            {
                Package package;
                try { package = PackageReader.Load(paths[i]); }
                catch(InvalidDataException e) when(i>=2)
                {
                    Debug.Log("Rejected "+i+" "+e.Message);
                    continue;
                }
                if(i>=2 || package.schema_version!=4+i || NormalPlayPackage.RuleVersion(package)!=3)
                    throw new Exception("Unexpected version "+i);
                using var demo = new DemoSession();
                if(!demo.Load(paths[i]) || !demo.IsRuleV3 || demo.SchemaVersion!=4+i)
                    throw new Exception("Demo failed "+demo.Message);
                var staff=package.characters[0];
                if(i==1 && (staff.personality_id!="quiet" || staff.reaction_style_id!="late" || staff.skill_id!="backup"))
                    throw new Exception("Lost personality");
                var session=NormalPlayPackage.StartV3(package,Path.GetDirectoryName(paths[i]),staff.character_id,
                    package.characters[1].character_id,package.interaction_types[0].interaction_type_id,42,null,null,false);
                if(session.TryPlay(session.Cursor,NormalPlayRulesV2.Match)!=ActionBlockV2.None)
                    throw new Exception("Cannot play");
                var first=session.History[0].Personality;
                if(i==0 ? first!=null : first==null || first.SkillDelta!=0 || first.StyleDelta!=0)
                    throw new Exception("Standalone role context");
                if(i==1)
                {
                    staff.reaction_style_id="early";
                    staff.skill_id="start";
                    var active=NormalPlayPackage.StartV3(package,Path.GetDirectoryName(paths[i]),staff.character_id,
                        package.characters[1].character_id,package.interaction_types[0].interaction_type_id,42,null,null,false);
                    if(active.TryPlay(active.Cursor,NormalPlayRulesV2.Match)!=ActionBlockV2.None ||
                        active.History[0].Personality.Transfer!=4) throw new Exception("Missing personality");
                    demo.Employees[0].reaction_style_id="early";
                    demo.Employees[0].skill_id="start";
                    string save=Path.Combine(root,"service");
                    using(var desk=new SingleSeatServiceV2(demo,save))
                    {
                        if(!desk.ReceiveCustomer(desk.Revision) ||
                            !desk.Seat(desk.Revision,demo.Employees[0],demo.Interactions[0]) ||
                            !desk.Play(desk.Revision,NormalPlayRulesV2.Match) ||
                            desk.Session.Rule3.History[0].Personality.Transfer!=4)
                            throw new Exception("Single seat failed: "+desk.SaveError);
                    }
                    using(var resumed=new SingleSeatServiceV2(demo,save))
                    {
                        if(resumed.Session.Rule3.History[0].Personality.Transfer!=4 ||
                            !resumed.ReadResult(resumed.Revision) ||
                            !resumed.Play(resumed.Revision,NormalPlayRulesV2.Match) ||
                            resumed.Session.Rule3.History[1].Personality.SkillApplied)
                            throw new Exception("Single seat duplicate trigger or lost profile");
                    }
                    string path = new ServiceSaveStoreV2(demo,save).SavePath;
                    string original=File.ReadAllText(path);
                    if(!original.Contains("staff_profiles")) throw new Exception("Missing profiles");
                    demo.Employees[0].personality_id="cool";
                    try
                    {
                        using var rejected=new SingleSeatServiceV2(demo,save);
                        throw new Exception("Changed profile accepted");
                    }
                    catch(InvalidDataException) { }
                    if(File.ReadAllText(path)!=original) throw new Exception("Damaged original");
                    demo.Employees[0].personality_id="quiet";
                    using var reopened=new SingleSeatServiceV2(demo,save);
                    if(reopened.Session.Rule3.ActionCount!=2) throw new Exception("Resume lost an action");
                }
            }
            File.WriteAllText(Path.Combine(root,"pass.txt"),"PASS v4/v5, single-seat profile resume and mismatch, personality transfer and "+(paths.Length-2)+" invalid packages");
            Application.Quit(0);
        }
        catch(Exception e) { Debug.LogException(e); Application.Quit(1); }
    }
}

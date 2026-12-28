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
            }
            File.WriteAllText(Path.Combine(root,"pass.txt"),"PASS v4/v5 first actions and "+(paths.Length-2)+" invalid packages");
            Application.Quit(0);
        }
        catch(Exception e) { Debug.LogException(e); Application.Quit(1); }
    }
}

#requires -Version 7
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$root=New-Item -ItemType Directory "$repo/TestResults/19HBuild-$([guid]::NewGuid().ToString('N'))"
Write-Host $root.FullName
foreach($sub in 'Assets/Editor','Packages','ProjectSettings'){New-Item -ItemType Directory "$root/$sub" | Out-Null}
Copy-Item "$repo/UnityGame/ProjectSettings/ProjectVersion.txt" "$root/ProjectSettings"
Copy-Item "$repo/UnityGame/Packages/manifest.json" "$root/Packages"
Copy-Item "$repo/UnityGame/Assets/PromptMatrixGame/Art/Resources" "$root/Assets" -Recurse
$runtime='UnityGame/Assets/PromptMatrixGame/Runtime'
foreach($source in (git -C $repo ls-files -- "$runtime/*.cs")){
    $name=Split-Path $source -Leaf
    if($name -in 'HeartDecoration.cs','StorePlaque.cs'){
        git -C $repo show "HEAD:$source" | Set-Content "$root/Assets/$name"
    }else{
        Copy-Item "$repo/$source" "$root/Assets"
    }
}
@"
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
public static class Build19HBuild
{
    public static void Run()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        new UnityEngine.GameObject("Camera").AddComponent<UnityEngine.Camera>();
        new UnityEngine.GameObject("PromptMatrixGame").AddComponent<PromptMatrixGame.GameScreen>();
        EditorSceneManager.SaveScene(scene,"Assets/Probe.unity");
        var result = BuildPipeline.BuildPlayer(new[] { "Assets/Probe.unity" },
            "Player/Probe.exe", BuildTarget.StandaloneWindows64, BuildOptions.Development);
        if(result.summary.result != BuildResult.Succeeded) throw new System.Exception("Build failed");
    }
}
"@ | Set-Content "$root/Assets/Editor/Build19HBuild.cs"
$process=Start-Process 'C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe' -WindowStyle Hidden -Wait -PassThru -ArgumentList @(
    '-batchmode','-nographics','-projectPath',('"'+$root+'"'),'-executeMethod','Build19HBuild.Run','-logFile',('"'+$root+'/build.log"'),'-quit')
if($process.ExitCode -or !(Test-Path "$root/Player/Probe.exe")){throw "See $root/build.log"}

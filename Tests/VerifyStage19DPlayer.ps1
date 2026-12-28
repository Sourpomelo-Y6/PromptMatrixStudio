#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^I43-[a-f0-9]{12}$')][string]$Fixture)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$root=New-Item -ItemType Directory "$repo/TestResults/19D-$([guid]::NewGuid().ToString('N'))"
Write-Host $root.FullName
foreach($sub in 'Assets/Editor','Packages','ProjectSettings'){New-Item -ItemType Directory "$root/$sub" | Out-Null}
Copy-Item "$repo/UnityGame/ProjectSettings/ProjectVersion.txt" "$root/ProjectSettings"
Copy-Item "$repo/UnityGame/Packages/manifest.json" "$root/Packages"
Copy-Item "$repo/TestResults/$Fixture/paths.txt" "$root/paths.txt"
$runtime='UnityGame/Assets/PromptMatrixGame/Runtime'
foreach($source in (git -C $repo ls-files -- "$runtime/*.cs")){
    $name=Split-Path $source -Leaf
    if($name -in 'HeartDecoration.cs','StorePlaque.cs'){
        git -C $repo show "HEAD:$source" | Set-Content "$root/Assets/$name"
    }else{
        Copy-Item "$repo/$source" "$root/Assets"
    }
}
Copy-Item "$PSScriptRoot/Stage19DPlayer.cs" "$root/Assets"
@"
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
public static class Build19D
{
    public static void Run()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        EditorSceneManager.SaveScene(scene,"Assets/Probe.unity");
        var result = BuildPipeline.BuildPlayer(new[] { "Assets/Probe.unity" },
            "Player/Probe.exe", BuildTarget.StandaloneWindows64, BuildOptions.Development);
        if(result.summary.result != BuildResult.Succeeded) throw new System.Exception("Build failed");
    }
}
"@ | Set-Content "$root/Assets/Editor/Build19D.cs"
$process=Start-Process 'C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe' -WindowStyle Hidden -Wait -PassThru -ArgumentList @(
    '-batchmode','-nographics','-projectPath',('"'+$root+'"'),'-executeMethod','Build19D.Run','-logFile',('"'+$root+'/build.log"'),'-quit')
if($process.ExitCode -or !(Test-Path "$root/Player/Probe.exe")){throw "See $root/build.log"}
$process=Start-Process "$root/Player/Probe.exe" -WindowStyle Hidden -Wait -PassThru -ArgumentList @(
    '-batchmode','-logFile',('"'+$root+'/player.log"'))
if($process.ExitCode -or !(Test-Path "$root/pass.txt")){throw "See $root/player.log"}
Get-Content "$root/pass.txt"

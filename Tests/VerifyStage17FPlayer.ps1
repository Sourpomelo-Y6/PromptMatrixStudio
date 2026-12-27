#requires -Version 7
param([ValidatePattern('^8D-[0-9a-f]{32}$')][string]$Fixture='8D-8308db6284b84ab48cc5500367fa406b',
    [ValidatePattern('^17FBuild-[a-f0-9]{12}$')][string]$Build)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$run=New-Item -ItemType Directory "$results/17FP-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Copy-Item -LiteralPath "$results/$Fixture/multi" -Destination "$run/package" -Recurse
$player=if($Build){"$results/$Build/TestResults/UnityBuild/Latest/PromptMatrixGame.exe"}else{"$results/UnityBuild/Latest/PromptMatrixGame.exe"}
foreach($stage in 'f17-create','f17-open','f17-close','f17-next'){
    $log="$run/$stage.log"
    $p=Start-Process -FilePath $player -PassThru -WindowStyle Hidden -ArgumentList @(
        '-screen-fullscreen','0','-screen-width','1280','-screen-height','720',
        '--manifest',('"'+$run+'/package/manifest.json"'),'--service-save-root',('"'+$run+'"'),
        '--service-save-stage',$stage,'-logFile',('"'+$log+'"'))
    if(!$p.WaitForExit(120000)){throw "Timed out: $log"}
    if($p.ExitCode -or !(Test-Path "$run/$stage.txt") -or (Select-String -Path $log -Pattern 'Exception:|Assertion failed')){
        Select-String -Path $log -Pattern 'Exception:|Assertion failed' | Select-Object -Last 5
        throw "See $log"
    }
    Get-Content "$run/$stage.txt"
}

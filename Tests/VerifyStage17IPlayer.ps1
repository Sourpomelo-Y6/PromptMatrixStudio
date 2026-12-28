#requires -Version 7
param([ValidatePattern('^17HBuild-[a-f0-9]{12}$')][string]$Build)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$run=New-Item -ItemType Directory "$results/17IP-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $run.FullName
$bin=if($Build){"$results/$Build/TestResults"}else{$results}
$p=Start-Process -FilePath "$bin/UnityBuild/Latest/PromptMatrixGame.exe" -WindowStyle Hidden -PassThru -ArgumentList @(
    '-screen-fullscreen','0','-screen-width','1280','-screen-height','720',
    '--service-save-root',('"'+$run+'"'),'--service-save-stage','i17-year','-logFile',('"'+$run+'/player.log"'))
$p.WaitForExit()
if($p.ExitCode -or !(Test-Path "$run/result.txt") -or (Select-String "$run/player.log" -Pattern 'Exception:|Assertion failed')){
    throw "See $run/player.log"
}
Get-Content "$run/result.txt"
Get-Content "$run/timings.csv"

#requires -Version 7
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$run=New-Item -ItemType Directory "$results/14IP-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $run.FullName
$p=Start-Process -FilePath "$results/UnityBuild/Latest/PromptMatrixGame.exe" -WindowStyle Hidden -PassThru -ArgumentList @(
    '-screen-fullscreen','0','-screen-width','1280','-screen-height','720',
    '--service-save-root',('"'+$run+'"'),'--service-save-stage','i14-year','-logFile',('"'+$run+'/player.log"'))
$p.WaitForExit()
if($p.ExitCode -or !(Test-Path "$run/result.txt") -or (Select-String "$run/player.log" -Pattern 'Exception:|Assertion failed')){
    throw "See $run/player.log"
}
Get-Content "$run/result.txt"
Get-Content "$run/timings.csv"

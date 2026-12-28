#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^19HBuild-[a-f0-9]{32}$')][string]$Build,[switch]$Neutral)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$run=New-Item -ItemType Directory "$results/19IP-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $run.FullName
$stage=if($Neutral){'i19-neutral'}else{'i19-year'}
$p=Start-Process -FilePath "$results/$Build/Player/Probe.exe" -WindowStyle Hidden -PassThru -ArgumentList @(
    '-screen-fullscreen','0','-screen-width','1280','-screen-height','720',
    '--service-save-root',('"'+$run+'"'),'--service-save-stage',$stage,'-logFile',('"'+$run+'/player.log"'))
$p.WaitForExit()
if($p.ExitCode -or !(Test-Path "$run/result.txt") -or (Select-String "$run/player.log" -Pattern 'Exception:|Assertion failed')){
    throw "See $run/player.log"
}
Get-Content "$run/result.txt"
Get-Content "$run/timings.csv"

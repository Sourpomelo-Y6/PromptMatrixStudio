#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^11H-year-[0-9a-f]{32}$')][string]$Daily)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$run=New-Item -ItemType Directory "$results/11HP-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $run.FullName
$p=Start-Process -FilePath "$results/UnityBuild/Latest/PromptMatrixGame.exe" -WindowStyle Hidden -PassThru -ArgumentList @(
    '-screen-fullscreen','0','-screen-width','1280','-screen-height','720',
    '--service-save-root',('"'+$run+'"'),'--service-save-stage','h11-year','-logFile',('"'+$run+'/player.log"'))
$p.WaitForExit()
if($p.ExitCode -or (Select-String "$run/player.log" -Pattern 'Exception:|Assertion failed')){throw "See $run/player.log"}
$rows=Get-Content "$run/year.csv"
$reference=Get-Content "$results/$Daily/year.csv"
if($rows.Count -ne 366 -or $reference.Count -ne 366){throw 'Incomplete series'}
foreach($i in 0..365){if($rows[$i] -cne $reference[$i]){throw "Daily mismatch $i"}}
Get-Content "$run/timings.csv"
Write-Host 'PASS 365 days matched'

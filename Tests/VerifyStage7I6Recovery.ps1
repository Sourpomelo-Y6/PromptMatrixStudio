#requires -Version 7
# Replay only a copy of a G6 manual-checkout checkpoint.
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$Id)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$source="$results/G6-$Id"
$name=(Get-FileHash "$source/package/manifest.json").Hash.ToLowerInvariant()+'.json'
$before=(Get-FileHash "$source/$name").Hash
$pending=Get-Content "$source/$name" -Raw|ConvertFrom-Json
if($pending.generation -ne 19 -or $pending.active.Count -ne 1 -or $pending.active[0].fee -ne 80 -or
   ($pending.receipts.fee -join ',') -ne '700,0'){throw 'Expected G6 pending manual fee'}
$root="$results/I6R-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $root
foreach($n in 1..3){
    $run="$root/$n"
    New-Item -ItemType Directory $run|Out-Null
    Copy-Item -LiteralPath "$source/package" -Destination "$run/package" -Recurse
    Copy-Item -LiteralPath "$source/$name" -Destination $run
    $p=Start-Process -FilePath "$results/UnityBuild/Latest/PromptMatrixGame.exe" -WindowStyle Hidden -PassThru -ArgumentList @(
        '-screen-fullscreen','0','-screen-width',1600,'-screen-height',900,'--service-save-stage','g6-i6-retry',
        '--service-save-root',('"'+$run+'"'),'--service-save-report',('"'+$run+'/report.json"'),'-logFile',('"'+$run+'/player.log"'))
    if(!$p.WaitForExit(90000)){Stop-Process -Id $p.Id;throw 'Timeout'}
    if($p.ExitCode -or !(Get-Content "$run/report.json" -Raw|ConvertFrom-Json).allPassed){throw "See $run/player.log"}
    $paid=Get-Content "$run/$name" -Raw|ConvertFrom-Json
    if($paid.generation -ne 20 -or $paid.active.Count -or ($paid.receipts.fee -join ',') -ne '700,0,80' -or
        $paid.receipts[2].id -ne $pending.active[0].id -or (Get-FileHash "$source/$name").Hash -ne $before){throw "Mismatch $n"}
    "Copy $n OK, generation 20, total 780"
}

#requires -Version 7.0
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe="$results/UnityBuild/Latest/PromptMatrixGame.exe"
$root="$results/H1-$([guid]::NewGuid().ToString('N').Substring(0,12))"
New-Item -ItemType Directory $root | Out-Null
Write-Host $root
$package="$root/package"
Copy-Item -LiteralPath "$results/UnityRule2-$RunId/hearts-full" -Destination $package -Recurse
$manifest="$package/manifest.json"
$data=Get-Content $manifest -Raw | ConvertFrom-Json
$data.characters[2].name='田中'
$data.features[0].name='お茶好き'
$data | ConvertTo-Json -Depth 30 | Set-Content $manifest -Encoding utf8NoBOM
$hash=(Get-FileHash $manifest).Hash.ToLowerInvariant()
$slot="$hash.json"
$checks=0
function Invoke-PlaytestStage($case,$stage,$generation) {
    $dir="$root/$case"
    if (!(Test-Path $dir)) {
        New-Item -ItemType Directory $dir | Out-Null
        Copy-Item -LiteralPath $package -Destination "$dir/package" -Recurse
    }
    $report="$dir/$stage.json"
    $player=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
        '-screen-fullscreen','0','-screen-width','1600','-screen-height','900',
        '--service-save-stage',"g6-$stage",'--service-save-root',('"' + $dir + '"'),
        '--service-save-report',('"' + $report + '"'),'-logFile',('"' + "$dir/$stage.log" + '"'))
    if (!$player.WaitForExit(90000)) { Stop-Process -Id $player.Id; throw "Timeout $case/$stage" }
    if ($player.ExitCode -ne 0) { throw "See $dir/$stage.log" }
    $result=Get-Content $report -Raw | ConvertFrom-Json
    if (!$result.allPassed -or !$result.checks.Count -or (Get-FileHash "$dir/package/manifest.json").Hash -ne $hash) { throw $stage }
    $script:checks+=$result.checks.Count
    if (!$generation) {
        if (Test-Path "$dir/$slot") { throw "Expected empty slot $case" }
        return
    }
    $save=Get-Content "$dir/$slot" -Raw | ConvertFrom-Json
    if ($save.generation -ne $generation -or $save.format_version -ne 3 -or $save.manifest_sha256 -ne $hash) { throw $stage }
    return $save
}
function Save-Checkpoint($case,$source,$generation) {
    Invoke-PlaytestStage $case h1-preview 0
    Copy-Item -LiteralPath "$root/$source/$slot" -Destination "$root/$case/$slot"
    if ((Get-FileHash "$root/$source/$slot").Hash -ne (Get-FileHash "$root/$case/$slot").Hash) { throw "Copy $case" }
    if ((Get-Content "$root/$case/$slot" -Raw | ConvertFrom-Json).generation -ne $generation) { throw $case }
}
Invoke-PlaytestStage A h1-preview 0
Invoke-PlaytestStage B h1-preview 0
$c=Invoke-PlaytestStage recovery h1-refusal 3
if (!$c.active[0].turns[0].recovery_only -or $c.active[0].initial_seed -ne 1950) { throw 'Recovery' }
Save-Checkpoint C recovery 3
$m=Invoke-PlaytestStage recovery h1-resume 7
if ($m.receipts.Count -ne 1 -or $m.active.Count -or $m.receipts[0].satisfaction -ne 25 -or $m.receipts[0].fee -ne 160) { throw 'Recovery ledger' }
$d=Invoke-PlaytestStage service start 10
if ($d.active[0].screen -ne 'Result' -or $d.active[0].turns.Count -ne 5 -or $d.active[0].initial_seed -ne 387276917) { throw 'Unread' }
Save-Checkpoint D service 10
$e=Invoke-PlaytestStage service read 11
if ($e.receipts.Count -or $e.active[0].satisfaction -ne 96 -or $e.active[0].fee -ne 700) { throw 'Unpaid' }
Save-Checkpoint E service 11
$null=Invoke-PlaytestStage service pay 14
$f=Invoke-PlaytestStage service manual 20
if ($f.active.Count -or ($f.receipts.satisfaction -join ',') -ne '96,-1,39' -or ($f.receipts.fee -join ',') -ne '700,0,80') { throw 'Ledger' }
[ordered]@{source=$RunId;manifest=$hash;player=(Get-FileHash $exe).Hash;checks=$checks;recovery=$m.receipts;ledger=$f.receipts} |
    ConvertTo-Json -Depth 15 | Set-Content "$root/summary.json"
"Passed $checks checks"

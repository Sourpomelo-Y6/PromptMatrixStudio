#requires -Version 7.0
# Use the generated hearts-full fixture from VerifyUnityRule2.ps1.
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) 'TestResults'
$exe=Join-Path $results 'UnityBuild/Latest/PromptMatrixGame.exe'
$source=Join-Path $results "UnityRule2-$RunId/hearts-full"
$run=Join-Path $results ('G4-'+[guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory $run | Out-Null
Write-Host $run
Copy-Item -LiteralPath $source -Destination "$run/package" -Recurse
$manifest="$run/package/manifest.json"
$data=Get-Content $manifest -Raw | ConvertFrom-Json
$data.characters=@($data.characters | Where-Object partner_role -eq 'player') +
    @($data.characters | Where-Object partner_role -ne 'player')
$data | ConvertTo-Json -Depth 30 | Set-Content $manifest -Encoding utf8NoBOM
$hash=(Get-FileHash $manifest).Hash
$report="$run/report.json"
$player=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
    '--service-save-stage','rule2-service','--service-save-root',('"' + $run + '"'),
    '--service-save-report',('"' + $report + '"'),'-logFile',('"' + "$run/player.log" + '"'))
if (!$player.WaitForExit(90000)) { Stop-Process -Id $player.Id; throw 'Player timeout' }
if ($player.ExitCode -ne 0) { throw "See $run/player.log" }
$result=Get-Content $report -Raw | ConvertFrom-Json
if (!$result.allPassed -or !$result.checks.Count -or (Get-FileHash $manifest).Hash -ne $hash -or
    !(Test-Path "$run/package/images") -or (Test-Path "$run/package/images.off") -or
    @(Get-ChildItem $run -File -Filter '*.json').Count -ne 1) { throw 'Unexpected service result or files' }
"Rule 2 service passed: $($result.checks.Count) checks"

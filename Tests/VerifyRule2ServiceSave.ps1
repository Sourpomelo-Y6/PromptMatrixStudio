#requires -Version 7.0
# Use the generated hearts-full fixture from VerifyUnityRule2.ps1.
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId, [switch]$FallbackOnly)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) 'TestResults'
$exe=Join-Path $results 'UnityBuild/Latest/PromptMatrixGame.exe'
$source=Join-Path $results "UnityRule2-$RunId/hearts-full"
$run=Join-Path $results ('G5-'+[guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory $run | Out-Null
Write-Host $run
Copy-Item -LiteralPath $source -Destination "$run/package" -Recurse
$manifest="$run/package/manifest.json"
$data=Get-Content $manifest -Raw | ConvertFrom-Json
$data.characters=@($data.characters | Where-Object partner_role -eq 'player') +
    @($data.characters | Where-Object partner_role -ne 'player')
$data | ConvertTo-Json -Depth 30 | Set-Content $manifest -Encoding utf8NoBOM
$hash=(Get-FileHash $manifest).Hash
$save="$run/slot/$($hash.ToLowerInvariant()).json"
$checks=0
function Invoke-Stage([string]$stage,[string]$label=$stage) {
    $report="$run/$label.json"
    $player=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
        '--service-save-stage',"g5-$stage",'--service-save-root',('"' + $run + '"'),
        '--service-save-report',('"' + $report + '"'),'-logFile',('"' + "$run/$label.log" + '"'))
    if (!$player.WaitForExit(90000)) { Stop-Process -Id $player.Id; throw "Timeout $label" }
    if ($player.ExitCode -ne 0) {
        Select-String -Path "$run/$label.log" -Pattern 'Exception:|Error:' | Select-Object -First 3 | Out-Host
        throw "See $run/$label.log"
    }
    $result=Get-Content $report -Raw | ConvertFrom-Json
    if (!$result.allPassed -or !$result.checks.Count) { throw $label }
    $script:checks+=$result.checks.Count
    Write-Host "$label OK"
}
if ($FallbackOnly) {
    $basic=Join-Path $results "UnityRule2-$RunId/hearts-c"
    Copy-Item -LiteralPath $basic -Destination "$run/fallback" -Recurse
    $heart=Get-Content "$run/fallback/manifest.json" -Raw | ConvertFrom-Json
    $heart.features=@(@{feature_id='tea';name='Tea'})
    $heart.characters[0].feature_ids=@('tea')
    $heart.characters[1].preferred_feature_ids=@('tea')
    $heart | ConvertTo-Json -Depth 30 | Set-Content "$run/fallback/manifest.json" -Encoding utf8NoBOM
    Copy-Item -LiteralPath "$run/fallback" -Destination "$run/relocated" -Recurse
    Invoke-Stage extra
    Write-Host "Fallback checks: $checks"
    return
}
$generations=[ordered]@{seat=1;result=2;read=3;final=10;checkout=11;settle=12;cancel=14;manual=19;complete=20;verify=20}
foreach ($stage in $generations.Keys) {
    Invoke-Stage $stage
    $text=[IO.File]::ReadAllText($save)
    $file=$text | ConvertFrom-Json
    if ($file.format_version -ne 3 -or $file.rule_version -ne 2 -or $file.package_version -ne 4 -or
        $file.generation -ne $generations[$stage]) { throw "Header $stage" }
    if ($stage -eq 'seat') { $id=$file.active[0].id }
    if ($stage -in 'result','read','final','checkout' -and $file.active[0].id -ne $id) { throw 'Changed visit ID' }
    if ($stage -eq 'result') {
        [IO.File]::WriteAllText("$save.interrupted.tmp",'{incomplete')
        Rename-Item -LiteralPath "$run/package" -NewName 'original'
        Copy-Item -LiteralPath "$run/original" -Destination "$run/package" -Recurse
    }
    if ($stage -eq 'final') { $unread=$text }
    if ($stage -eq 'checkout') { $pending=$text }
    if ($stage -eq 'settle') {
        if ($file.active.Count -ne 0 -or $file.receipts[0].id -ne $id) { throw 'Non-atomic settlement' }
        [IO.File]::WriteAllText("$save.before-replace.tmp",$pending)
    }
    if ($stage -eq 'complete') { $complete=$text }
}
$bad=[ordered]@{
    format=$complete.Replace('"format_version":3','"format_version":2')
    future=$complete.Replace('"format_version":3','"format_version":99')
    rule=$complete.Replace('"rule_version":2','"rule_version":1')
    manifest=$complete.Replace($hash.ToLowerInvariant(),('0'*64))
    duplicate=$complete.Replace($file.receipts[1].id,$id)
    fee=$complete.Replace('"fee":700','"fee":600')
    seed=$unread.Replace('"seed":1362698070','"seed":1362698071')
    candidate=$unread.Replace('"candidate":"','"candidate":"missing-')
    visit=$unread.Replace('"visit":0','"visit":1')
    recovery=$unread.Replace('"recovery_used":false','"recovery_used":true')
    special=$unread.Replace('"counted":true','"counted":false')
    screen=$unread.Replace('"screen":"Result"','"screen":"Playing"')
    generation=$pending.Replace('"generation":11','"generation":12')
    truncated='{'
}
try {
    foreach ($key in $bad.Keys) {
        if ($bad[$key] -cin $complete,$pending,$unread) { throw "Unchanged mutation $key" }
        [IO.File]::WriteAllText($save,$bad[$key])
        Invoke-Stage invalid $key
        if ([IO.File]::ReadAllText($save) -cne $bad[$key]) { throw "Changed invalid file $key" }
    }
} finally { [IO.File]::WriteAllText($save,$complete) }
[pscustomobject]@{checks=$checks;stages=$generations.Count;invalid=$bad.Count;generation=$file.generation} |
    ConvertTo-Json | Tee-Object -FilePath "$run/summary.json"

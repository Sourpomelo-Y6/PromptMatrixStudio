# Capture with the pre-7G Debug Player once. Replay never regenerates the reference.
[CmdletBinding(DefaultParameterSetName='Replay')]
param(
    [Parameter(Mandatory,ParameterSetName='Capture')][ValidatePattern('^[0-9a-f]{32}$')][string]$CaptureRunId,
    [Parameter(Mandatory,ParameterSetName='Replay')][ValidatePattern('^[0-9a-f]{12}$')][string]$BaselineId
)
$ErrorActionPreference = 'Stop'
$results = Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe = Join-Path $results 'UnityBuild/Latest/PromptMatrixGame.exe'
$capture = $PSCmdlet.ParameterSetName -eq 'Capture'
$id = [guid]::NewGuid().ToString('N').Substring(0,12)
$run = Join-Path $results "G1-$id"
New-Item -ItemType Directory $run | Out-Null
Write-Host $run
if ($capture) {
    $base = $run
    $source = Join-Path $results "UnityVerification-$CaptureRunId"
    Copy-Item -LiteralPath "$source/normal/ordered" -Destination "$base/2" -Recurse
    Copy-Item -LiteralPath "$source/service-v4" -Destination "$base/4" -Recurse
} else {
    $base = Join-Path $results "G1-$BaselineId"
    $index = Get-Content "$base/index.json" -Raw | ConvertFrom-Json
    foreach ($file in $index.files) {
        if ((Get-FileHash "$base/$($file.name)").Hash -ne $file.hash) { throw "Changed reference: $($file.name)" }
    }
}
function Invoke-Checkpoint($stage,$label) {
    $report = "$run/$label.json"
    $process = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
        '--manifest', ('"' + $manifest + '"'), '--service-save-root', ('"' + $slot + '"'),
        '--service-save-stage', $stage, '--service-save-report', ('"' + $report + '"'),
        '-logFile', ('"' + "$run/$label.log" + '"'))
    if (!$process.WaitForExit(90000)) { Stop-Process -Id $process.Id; throw "Timeout $label" }
    if ($process.ExitCode -ne 0 -or !(Get-Content $report -Raw | ConvertFrom-Json).allPassed) { throw "Failed $label" }
}
$rows = @()
foreach ($version in 2,4) {
    # The image rollback test temporarily renames the images directory. Use a disposable copy.
    Copy-Item -LiteralPath "$base/$version" -Destination "$run/pkg$version" -Recurse
    $manifest = "$run/pkg$version/manifest.json"
    $sha = (Get-FileHash $manifest).Hash.ToLowerInvariant()
    $stages = if ($version -eq 2) { 'first','second' } else {
        'v4-seat','v4-result','v4-read','v4-final','v4-checkout','v4-settle','v4-cancel','v4-resume'
    }
    $previous = $null
    foreach ($stage in $stages) {
        $slot = "$run/s-$stage"
        New-Item -ItemType Directory $slot | Out-Null
        $path = "$slot/$sha.json"
        if ($previous) { New-Item -ItemType File "$path.lock" | Out-Null; Copy-Item -LiteralPath "$base/ref-$previous.json" -Destination $path }
        if ($capture) {
            Invoke-Checkpoint $stage $stage
            Copy-Item -LiteralPath $path -Destination "$base/ref-$stage.json"
        } else {
            if ($previous) {
                Invoke-Checkpoint $stage $stage
                $actual = Get-Content $path -Raw | ConvertFrom-Json
                $expected = Get-Content "$base/ref-$stage.json" -Raw | ConvertFrom-Json
                # Only visits started by this transition receive a fresh random ID.
                if ($stage -in 'second','v4-cancel') {
                    $new = if ($stage -eq 'second') { $actual.receipts[1] } else { $actual.active[0] }
                    $old = if ($stage -eq 'second') { $expected.receipts[1] } else { $expected.active[0] }
                    if (!$new.id -or $new.id -eq $actual.receipts[0].id) { throw "Invalid ID: $stage" }
                    $new.id = $old.id
                }
                if (($actual | ConvertTo-Json -Depth 30 -Compress) -cne ($expected | ConvertTo-Json -Depth 30 -Compress)) {
                    throw "Save mismatch: $stage"
                }
            }
            # Probe the original bytes separately from the newly written transition.
            $slot = "$run/read-$stage"
            New-Item -ItemType Directory $slot | Out-Null
            $path = "$slot/$sha.json"
            Copy-Item -LiteralPath "$base/ref-$stage.json" -Destination $path
            $before = Get-Item $path
            $stamp = $before.LastWriteTimeUtc
            $hash = (Get-FileHash $path).Hash
            Invoke-Checkpoint "inspect-$stage" "inspect-$stage"
            if ((Get-FileHash $path).Hash -ne $hash -or (Get-Item $path).LastWriteTimeUtc -ne $stamp) { throw "Load rewrote $stage" }
        }
        $data = Get-Content $path -Raw | ConvertFrom-Json
        if ($data.rule_version -ne 1 -or $data.package_version -ne $version -or $data.format_version -ne ($version/2) -or
            $data.manifest_sha256 -cne $sha -or !$data.next_customer_id) { throw "Wrong header $stage" }
        $rows += [ordered]@{stage=$stage; generation=$data.generation; nextCustomer=$data.next_customer_id
            receipts=$data.receipts.Count; occupied=$data.occupied; sales=[int]($data.receipts | Measure-Object fee -Sum).Sum}
        $previous = $stage
    }
}
if ($capture) {
    $files = foreach ($name in @('2/manifest.json','4/manifest.json') + @($rows | ForEach-Object {"ref-$($_.stage).json"})) {
        @{name=$name;hash=(Get-FileHash "$base/$name").Hash}
    }
    @{files=$files;source=$CaptureRunId;assembly=(Get-FileHash "$results/UnityBuild/Latest/PromptMatrixGame_Data/Managed/Assembly-CSharp.dll").Hash} |
        ConvertTo-Json -Depth 5 | Set-Content "$base/index.json"
}
$rows | ConvertTo-Json | Set-Content "$run/summary.json"
$rows | ForEach-Object {[pscustomobject]$_} | Format-Table

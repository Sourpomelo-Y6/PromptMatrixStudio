#requires -Version 7.0
# Pass the IDs printed by the individual checks, in the order in $sizes below.
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][ValidateCount(5,5)][string[]]$VisitIds,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][ValidateCount(5,5)][string[]]$ServiceIds,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$WpfId,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$FloorId,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$ExchangeId
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$sizes='1024x768','1280x720','1400x900','1600x900','1920x1080'
function Test-Frames([string]$path,[string]$pattern,[int]$count,[string]$size) {
    $files=@(Get-ChildItem -LiteralPath $path -File -Filter $pattern)
    if ($files.Count -ne $count) { throw "Expected $count images in $path" }
    foreach ($file in $files) {
        $image=[Drawing.Bitmap]::new($file.FullName)
        try {
            if ("$($image.Width)x$($image.Height)" -ne $size) { throw "Size $file" }
            $colors=[Collections.Generic.HashSet[int]]::new()
            for ($x=12;$x -lt $image.Width;$x+=45) {
                for ($y=12;$y -lt $image.Height;$y+=45) { [void]$colors.Add($image.GetPixel($x,$y).ToArgb()) }
            }
            if ($colors.Count -lt 12) { throw "Blank $file" }
        } finally { $image.Dispose() }
    }
}
$firstTurns=$firstScores=$null
for ($i=0;$i -lt $sizes.Count;$i++) {
    $size=$sizes[$i]
    $root="$results/UnityRule2-$($VisitIds[$i])"
    $service="$results/G6-$($ServiceIds[$i])"
    & "$PSScriptRoot/CompareRule2Visits.ps1" -Root $root -CheckPlayer
    # Candidate GUIDs are generated independently for each export. Within each pair they must match.
    $turns=@(Get-Content "$root/unity.tsv" | ForEach-Object {
        $parts=$_ -split "`t"
        if ($parts.Count -ne 30) { throw "Columns $size" }
        $parts[19]=''
        $parts -join "`t"
    })
    $scores=Get-Content "$root/unity-scores.tsv" -Raw
    if ($turns.Count -ne 94) { throw "Turns $size" }
    if (!$i) { $firstTurns=$turns; $firstScores=$scores }
    if (($turns -join "`n") -cne ($firstTurns -join "`n") -or $scores -cne $firstScores) { throw "Resolution mismatch $size" }
    if (!(Select-String -LiteralPath "$root/player.log" -SimpleMatch 'PROMPT_MATRIX_RULE2_SCREEN_OK')) {
        throw "Missing Player completion marker $size"
    }
    $checks=0
    $expectedChecks=78
    foreach ($stage in 'start','read','pay','manual') {
        $report=Get-Content "$service/$stage.json" -Raw | ConvertFrom-Json
        if (!$report.allPassed) { throw "Service $stage $size" }
        if ($stage -eq 'start' -and $report.checks -contains 'Normal play has no resume banner') { $expectedChecks=81 }
        if ($expectedChecks -eq 81 -and $stage -in 'pay','manual' -and $report.checks -notcontains 'Accept') {
            throw "Missing finish confirmation $stage $size"
        }
        $checks+=$report.checks.Count
    }
    $hash=(Get-FileHash "$service/package/manifest.json").Hash.ToLowerInvariant()
    $file=Get-Content "$service/$hash.json" -Raw | ConvertFrom-Json
    if ($checks -ne $expectedChecks -or $file.format_version -ne 3 -or $file.generation -ne 20 -or
        $file.active.Count -ne 0 -or ($file.receipts.satisfaction -join ',') -ne '96,-1,39' -or
        ($file.receipts.fee -join ',') -ne '700,0,80') { throw "Service ledger $size" }
    foreach ($id in $FloorId,$ExchangeId) {
        $entry=@(Get-Content "$results/Floor-$id/summary.json" -Raw | ConvertFrom-Json | ForEach-Object { $_ } |
            Where-Object size -eq $size)
        $expected=if ($id -eq $FloorId) {43} else {61}
        if ($entry.Count -ne 1 -or $entry[0].checks -ne $expected) { throw "Legacy UI $id $size" }
    }
    Test-Frames $root '*.png' 14 $size
    Test-Frames $service '*.png' 10 $size
    Test-Frames "$results/Floor-$FloorId/$size" '*.png' 15 $size
    Test-Frames "$results/Floor-$ExchangeId/$size" '*.png' 31 $size
    Test-Frames "$results/WpfRule2-$WpfId" "score-$size.png" 1 $size
    "$size passed: 70 Player captures, WPF summary, 94 turns and 20 scores, $checks service checks and 104 legacy UI checks"
}

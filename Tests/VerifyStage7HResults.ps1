#requires -Version 7.0
# Use the same H1 fixture for the before/after comparison. All inputs are read-only.
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][ValidateCount(5,5)][string[]]$PlayIds,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$BeforeId,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$WpfId,
    [switch]$Legacy150
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$before="$results/H2-$BeforeId"
$sizes='1024x768','1280x720','1400x900','1600x900','1920x1080'
$counts=@{A=6;B=8;C=5;D=6;E=2;Conflict=5}
$required=@{
    A='Both modes visible','Fixed mode buttons','Solo has no ledger','Bill detail','Posted'
    B='Modal blocks exchange','Back leaves slot and state unchanged','Cancel save rollback','Uncommitted cancel receipt','Cancelled'
    C='Default focus returns safely','Restart discards unconfirmed finish','Restricted','Manual amount','Paid'
    D='Resume notice','Still unread','Read rollback','Restored bill','Posted once'
    E='Locked','Unpaid guide','Retry action','Retried'
    Conflict='Conflict leaves old session intact','Reload winning turn','Normal play has no resume banner','Unread store return'
}
$expectedChecks=150
if (!$Legacy150) {
    $required.E += 'Persistent sharing rollback','Transient sharing recovered','Reload single receipt'
    $expectedChecks=154 # Three assertions and the second CheckoutAction press.
}
function Get-ComparableSave([string]$dir) {
    $hash=(Get-FileHash -LiteralPath "$dir/package/manifest.json").Hash.ToLowerInvariant()
    $save=Get-Content -LiteralPath "$dir/$hash.json" -Raw | ConvertFrom-Json
    if ($save.format_version -ne 3 -or $save.rule_version -ne 2 -or $save.manifest_sha256 -cne $hash) {throw "Header $dir"}
    foreach ($entry in @($save.active)+@($save.receipts)) {
        if (!$entry.id) {throw "Missing visit ID $dir"}
        # A new visit has a distinct ID. Keep all candidate IDs and RNG states.
        $entry.id=''
    }
    $save | ConvertTo-Json -Depth 32 -Compress
}
function Test-Image([string]$path,[string]$size) {
    $image=[Drawing.Bitmap]::new($path)
    try {
        if ("$($image.Width)x$($image.Height)" -ne $size) {throw "Size $path"}
        $colors=[Collections.Generic.HashSet[int]]::new()
        for($x=4;$x -lt $image.Width -and $colors.Count -lt 12;$x+=8) {
            for($y=4;$y -lt $image.Height;$y+=8){[void]$colors.Add($image.GetPixel($x,$y).ToArgb())}
        }
        if($colors.Count -lt 12){throw "Blank $path"}
    } finally { $image.Dispose() }
}
for ($i=0;$i -lt $sizes.Count;$i++) {
    $size=$sizes[$i]
    $root="$results/H2-$($PlayIds[$i])"
    if ((Get-Content "$root/wpf.csv" -Raw) -cne (Get-Content "$before/wpf.csv" -Raw)) {throw "WPF $size"}
    $rows=Import-Csv "$root/results.csv"
    if ($rows.Count -ne $counts.Count) {throw "Cases $size"}
    $checks=0
    foreach ($case in $counts.Keys) {
        $dir="$root/$case"
        $row=@($rows | Where-Object Case -eq $case)
        if($row.Count -ne 1 -or $row[0].Size -ne $size){throw "Case $case $size"}
        $stages=switch($case){C {'h5-close','h2-C'} D {'h2-D','h2-resume'} Conflict {'h2-conflict'} default {"h2-$case"}}
        $labels=@(foreach ($stage in $stages) {
            $report=Get-Content "$dir/$stage.json" -Raw|ConvertFrom-Json
            if(!$report.allPassed){throw "$stage $size"}
            $report.checks
        })
        if($labels.Count -ne $row[0].Checks){throw "Report $case $size"}
        foreach($label in $required[$case]){if($labels -notcontains $label){throw "$label $size"}}
        $checks+=$labels.Count
        if ((Get-ComparableSave $dir) -cne (Get-ComparableSave "$before/$case")){throw "Save changed $case $size"}
        $shots=@(Get-ChildItem $dir -Filter '*.png' -File)
        if ($shots.Count -ne $counts[$case]) {throw "Frames $case $size"}
        foreach($shot in $shots){Test-Image $shot.FullName $size}
    }
    if ($checks -ne $expectedChecks) {throw "Checks $size"}
    if ((Get-FileHash "$root/D/01-before.png").Hash -ne (Get-FileHash "$root/D/03-resumed.png").Hash) {throw "Resume $size"}
    foreach($name in 'manual','score'){Test-Image "$results/WpfRule2-$WpfId/$name-$size.png" $size}
    "$size matched H2: $checks checks, 6 saves, WPF receipts, 32 Player and 2 WPF frames"
}

#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$Affinity,
    [ValidateSet('Before','After')][string]$Timing='After',
    [ValidateRange(0,100)][int]$OpenMin=70,
    [ValidateRange(0,100)][int]$CaptureMin=80,
    [ValidateRange(0,100)][int]$OpenChance=50,
    [ValidatePattern('^[DMIFC]{1,5}$')][string]$Order,
    [uint32]$Seed=1077,
    [ValidateRange(0,1000000)][int]$Samples=0,
    [ValidateSet('Table','Json','Object')][string]$OutputFormat='Table'
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'NormalPlayV2Actions.ps1')
. (Join-Path $PSScriptRoot 'NormalPlayV2Reactions.ps1')
if (!('Trial7D.HeartTrial' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'NormalPlayHeartTrial.cs') -CompilerOptions '/define:DEBUG','/optimize-'
}
$ids = [ordered]@{ D='move_directly'; M='match_partner'; I='move_intensely'; F='feint_stop'; C='capture_heart' }
$effects.capture_heart = @{ Cost=2; Intimacy=0; Excitement=0; Burden=0 }
$trial = [Trial7D.HeartTrial]::new()
$trial.ActionIds = [string[]]$ids.Values
$trial.ReactionIds = [string[]]$reactionEffects.Keys
$trial.Actions = foreach ($id in $ids.Values) {
    $a = $effects[$id]
    ,([int[]]@($a.Cost,$a.Intimacy,$a.Excitement,$a.Burden))
}
$trial.Reactions = foreach ($r in $reactionEffects.Values) {
    ,([int[]]@($r.Intimacy,$r.Excitement,$r.Burden))
}
$trial.OpenMin = $OpenMin
$trial.CaptureMin = $CaptureMin
$trial.Chance = $OpenChance
$trial.Before = $Timing -eq 'Before'
$trial.GetWeights = {
    param($code,$state)
    $last = $ids[[string]$state.Last]
    $prior = $ids[[string]$state.Prior]
    $reaction = if ($state.Reaction -ge 0) { $trial.ReactionIds[$state.Reaction] }
    # Capture borrows direct movement's draw only, without its base deltas.
    $action = if ($code -eq 'C') { 'move_directly' } else { $ids[[string]$code] }
    $dist = Get-TrialWeights $action $state $Affinity.IsPresent $last $prior $reaction
    return ,([int[]]$dist.Weights.Values)
}
if ($Order) {
    $Order = $Order.ToUpperInvariant()
    $sample = if ($Samples) { $trial.Measure($Order,$Samples) }
    $steps = $trial.Play($Order,$Seed)
    $report = [pscustomobject]@{
        Order=$Order; Seed=$Seed; Sample=$sample; Steps=$steps; Unplayed=$Order.Substring($steps.Count)
        Timing=$Timing; Affinity=$Affinity.IsPresent; OpenMin=$OpenMin; CaptureMin=$CaptureMin; OpenChance=$OpenChance
    }
} else {
    if ($Samples) { throw 'Samples は -Order と組み合わせて指定してください。' }
    $report = $trial.Search($Seed)
}
if ($OutputFormat -eq 'Object') { return ,$report }
if ($OutputFormat -eq 'Json') { return (ConvertTo-Json -InputObject $report -Depth 6) }
"体力8・5手　相性一致 $($Affinity.IsPresent)　判定 $Timing　親密度 $OpenMin　高揚度 $CaptureMin　抽選 $OpenChance%"
'D 素直　M 合わせる　I 激しく　F フェイント　C 心をつかむ'
if ($Order) {
    $steps | ForEach-Object {
        [pscustomobject]@{
            手=$_.Turn; 行動=$_.Action; 反応=$_.Reaction; 特殊=$_.Special
            体力=$_.After.Stamina; 親密=$_.After.Intimacy; 高揚=$_.After.Excitement
            負担=$_.After.Burden; 抽選=$_.OpenRoll
        }
    } | Format-Table -AutoSize
    if ($Samples) {
        "固定seed集合の実測（$Samples 件）"
        foreach ($key in 'Capture','Open','Together') {
            '{0}  {1} / {2}  ({3:F3}%)' -f $key,$sample.$key,$Samples,(100.0*$sample.$key/$Samples)
        }
        if ($null -ne $sample.ExampleSeed) { "同時発動の再現seed　$($sample.ExampleSeed)" }
    }
    if ($report.Unplayed) { "実行できなかった指定　$($report.Unplayed)" }
} else {
    $hits = @($report | Where-Object SeedTogether)
    "seed $Seed で同時発動 $($hits.Count) 通り　$(($hits | ForEach-Object Order) -join ' ')"
    foreach ($key in 'Together','Capture','Open') {
        $pool = if ($key -eq 'Open') { $report | Where-Object Order -NotMatch 'C' }
                else { $report | Where-Object Order -Match 'C$' }
        $valid = @($pool | Where-Object { $_.$key -gt 0 } | Sort-Object @{Expression=$key;Descending=$true},Order)
        "$key　成立可能 $($valid.Count) / $($pool.Count) 通り（単位 %）"
        $valid | Select-Object -First 5 | ForEach-Object {
            [pscustomobject]@{
                順番=$_.Order; つかむ='{0:F5}' -f (100*$_.Capture)
                開く='{0:F5}' -f (100*$_.Open); 同時='{0:F5}' -f (100*$_.Together)
            }
        } | Format-Table -AutoSize
    }
}

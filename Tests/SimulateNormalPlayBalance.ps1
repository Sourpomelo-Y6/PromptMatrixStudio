#requires -Version 7.0
[CmdletBinding()]
param(
    [uint32]$TraceSeed,
    [ValidateRange(1,100000)][int]$Samples=10000,
    [ValidateSet('Table','Json','Object')][string]$OutputFormat='Table'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
if (!('Trial7D.Balance' -as [type])) {
    $sources = @('NormalPlayHeartTrial.cs','NormalPlayScoreTrial.cs','NormalPlayBalance.cs') |
        ForEach-Object { Join-Path $PSScriptRoot $_ }
    $sources += Join-Path $repo 'UnityGame/Assets/PromptMatrixGame/Runtime/NormalPlaySession.cs'
    Add-Type -Path $sources -CompilerOptions '/define:DEBUG','/optimize-'
}
$OpenChance=50
$OpenMin=70
$CaptureMin=80
$Timing='After'
$styles = [Enum]::GetValues([Trial7D.Style])
$trace = $PSBoundParameters.ContainsKey('TraceSeed')
function Measure-PlayStyle($Policy,[int]$Stamina,[int]$Limit,[string]$Model) {
    if (!$trace) { return $balance.Measure($Policy,$Samples,$Stamina,$Limit,$Model) }
    $visit = $balance.Run($Policy,$TraceSeed,$Stamina,$Limit,$Model)
    [pscustomobject]@{
        Model=$Model; Policy=[string]$Policy; Affinity=$matched; Stamina=$Stamina; Limit=$Limit
        Seed=$TraceSeed; Turns=$visit.Steps.Count; End=$visit.End; Satisfaction=$visit.Points.Total
        Actions=$visit.Steps.Action -join ','; Steps=$visit.Steps
    }
}
$rows = foreach ($matched in $false,$true) {
    $Affinity = [switch]$matched
    . (Join-Path $PSScriptRoot 'InitializeNormalPlayHeartTrial.ps1')
    $balance = [Trial7D.Balance]::new($trial,$matched)
    foreach ($policy in 'Match','Intense','Alternate','Recover') {
        Measure-PlayStyle $policy 5 3 'V1'
    }
    foreach ($pair in @(@(5,3),@(7,5),@(8,4),@(8,5),@(8,6),@(9,5),@(12,8))) {
        foreach ($style in $styles) {
            Measure-PlayStyle $style $pair[0] $pair[1] 'Base'
        }
    }
    foreach ($model in 'Recovery','Stop70','Open65','Burden15','Diminish','EndEase','Tuned','TunedRecovery','TunedLimited') {
        $tuned = $model.StartsWith('Tuned')
        $trial.OpenMin = if ($tuned -or $model -eq 'Open65') {65} else {70}
        $trial.DiminishingMatch = $tuned -or $model -eq 'Diminish'
        $trial.Actions[2][3] = if ($tuned -or $model -eq 'Burden15') {15} else {20}
        foreach ($style in $styles) {
            Measure-PlayStyle $style 8 5 $model
            if ($model -eq 'Tuned') { Measure-PlayStyle $style 9 5 $model }
        }
    }
}
if ($OutputFormat -eq 'Object') { return $rows }
if ($OutputFormat -eq 'Json') { return (ConvertTo-Json -InputObject $rows -Depth 8) }
if ($trace) { $rows | Format-Table Model,Affinity,Stamina,Limit,Policy,End,Satisfaction,Actions -AutoSize; return }
$rows | Format-Table Model,Affinity,Stamina,Limit,Policy,Satisfaction,Turns,Remaining,Capture,Open,Together,Forced,Manual -AutoSize

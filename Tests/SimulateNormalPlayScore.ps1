#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidatePattern('^[DMIFC]{0,5}$')][AllowEmptyString()][string]$Order='IMIMC',
    [switch]$Manual,
    [switch]$Recovery,
    [switch]$Affinity,
    [ValidateSet('Before','After')][string]$Timing='After',
    [ValidateRange(0,100)][int]$OpenMin=70,
    [ValidateRange(0,100)][int]$CaptureMin=80,
    [ValidateRange(0,100)][int]$OpenChance=50,
    [uint32]$Seed=1077,
    [ValidateRange(0,1000000)][int]$Compare=0,
    [ValidateSet('Table','Json','Object')][string]$OutputFormat='Table'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'InitializeNormalPlayHeartTrial.ps1')
$scoring = [Trial7D.ScoreTrial]::new($trial,$Affinity.IsPresent)
if ($Compare) {
    foreach ($option in 'Order','Manual','Recovery','Seed') {
        if ($PSBoundParameters.ContainsKey($option)) { throw "固定手順の比較には -$option を指定できません。" }
    }
    $report = $scoring.Compare($Compare)
} else {
    if (!$Order -and !$Manual) { throw '0手取消には -Manual を指定してください。' }
    $report = $scoring.Evaluate($Order.ToUpperInvariant(),$Seed,$Manual.IsPresent,$Recovery.IsPresent)
}
if ($OutputFormat -eq 'Object') { return $report }
if ($OutputFormat -eq 'Json') { return (ConvertTo-Json -InputObject $report -Depth 7) }
"体力8・5手　相性一致 $($Affinity.IsPresent)　判定 $Timing　親密度 $OpenMin　高揚度 $CaptureMin　抽選 $OpenChance%"
if ($Compare) {
    "全 $Compare 件　IMIMC 同時発動 $($report.Simultaneous) 件（体力切れ併発 $($report.SimultaneousExhausted) 件）"
    if ($null -ne $report.RefusalOverlapSeed) { "同時発動と拒否が重なる例　seed $($report.RefusalOverlapSeed)" }
    "III 途中の拒否 $($report.Refused) 件　以後Mで中断せずに完了 $($report.Recovered) 件"
    "III 後に負担70以上かつ続行可能 $($report.Eligible) 件"
    if ($report.Eligible) {
        '平均満足度　手動 {0:F2}（一律減点 {1:F2}）　続行I {2:F2}　続行MM {3:F2}' -f $report.Manual,$report.FlatManual,$report.Intense,$report.Recovery
        "中断　続行I $($report.ForcedIntense) 件　続行MM $($report.ForcedRecovery) 件"
        "手動が続行Iを上回る $($report.ManualWins) 件　同点 $($report.Ties) 件　続行MMが手動を上回る $($report.RecoveryWins) 件"
        if ($null -ne $report.ExampleSeed) { "比較例のseed　$($report.ExampleSeed)" }
    }
    return
}
$report.Steps | ForEach-Object {
    [pscustomobject]@{
        手=$_.Turn; 行動=$_.Action; 反応=$_.Reaction; 特殊=$_.Special
        体力=$_.After.Stamina; 親密=$_.After.Intimacy; 高揚=$_.After.Excitement; 負担=$_.After.Burden
    }
} | Format-Table -AutoSize
$labels = @{
    Down='ダウン'; Burden='負担上限'; Refusal='拒否'; Stamina='体力切れ'; TurnLimit='手数上限'
    Manual='手動終了'; Cancelled='0手取消'; Pending='続行可能'; Blocked='指定行動を選べない'
}
"seed $Seed　$($labels[$report.End])　未実行 $($report.Unplayed)"
$s = $report.Points
if ($null -eq $s) { '満足度なし'; return }
"基本 $($s.Base)　相性 $($s.Affinity)　反応 $($s.Reactions)　親密 $($s.Intimacy)　高揚 $($s.Excitement)　負担 $($s.Burden)　特殊 $($s.Special)　終了 $($s.Ending)"
"合計 $($s.Raw)　満足度 $($s.Total)　終了時の一律減点案 $($report.FlatTotal)"

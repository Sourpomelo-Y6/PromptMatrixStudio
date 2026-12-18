#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$scriptPath = Join-Path $PSScriptRoot 'SimulateNormalPlayBalance.ps1'
$rows = & $scriptPath -OutputFormat Object -Samples 10000
$index = @{}
foreach ($r in $rows) {
    $key="$($r.Model)/$($r.Affinity)/$($r.Stamina)/$($r.Limit)/$($r.Policy)"
    $index.Add($key,$r)
    $actions=$r.Normal+$r.Favorable+$r.Eager+$r.Confused+$r.Refuse+$r.Collapse
    if ($r.Count -ne 10000 -or $actions -ne [math]::Round($r.Turns*$r.Count) -or
        $r.Turns -gt $r.Limit -or $r.Turns -lt 1 -or $r.Remaining -lt 0 -or $r.Remaining -gt $r.Stamina -or
        [math]::Abs($r.Forced+$r.Exhausted+$r.Manual+$r.Complete-100) -gt 0.0001 -or
        [math]::Abs($r.Forced-$r.Down-$r.Overload-$r.Refused) -gt 0.0001 -or
        $r.P10 -gt $r.Median -or $r.Median -gt $r.P90 -or $r.P90 -gt 100 -or $r.P10 -lt 0 -or
        $r.Together -gt $r.Open -or $r.Together -gt $r.Capture -or
        $r.AnySpecial -lt $r.Open -or $r.AnySpecial -lt $r.Capture -or
        $r.AnySpecial -gt ($r.Open+$r.Capture+0.0001) -or
        ($r.Model -eq 'V1' -and ($r.AnySpecial -or $r.Forced -or $r.Feints))) {
        throw "Unbalanced results for $key"
    }
}
if ($index.Count -ne 246) { throw 'Missing comparisons' }
foreach ($a in 'False','True') {
    $base=$index["Base/$a/8/5/Special"]
    $ease=$index["EndEase/$a/8/5/Special"]
    if ($base.Together -ne $ease.Together -or $base.Exhausted -ne $ease.Exhausted -or
        $ease.Satisfaction -le $base.Satisfaction -or $index["Base/$a/5/3/Special"].Together -ne 0 -or
        $index["Base/$a/12/8/Match"].Turns -le 5 -or $index["Base/$a/8/5/Adaptive"].Feints -eq 0 -or
        $index["TunedLimited/$a/8/5/Special"].Forced -ge $index["Tuned/$a/8/5/Special"].Forced -or
        $index["TunedLimited/$a/8/5/Special"].Forced -le $index["TunedRecovery/$a/8/5/Special"].Forced) {
        throw "Unexpected scenario difference for $a"
    }
}
if ($index['Base/True/8/5/Special'].Together -ne 3.57 -or $index['V1/False/5/3/Match'].Satisfaction -ne 58.88) {
    throw 'Reference sample changed'
}
$trace = & $scriptPath -OutputFormat Object -TraceSeed 387276917
$example = $trace | Where-Object { $_.Model -eq 'Base' -and $_.Affinity -and $_.Policy -eq 'Special' -and $_.Stamina -eq 8 -and $_.Limit -eq 5 }
if ($example.Satisfaction -ne 96 -or $example.End -ne 'Stamina' -or $example.Steps[-1].Special -ne 'capture_and_open') {
    throw 'Simultaneous ending changed'
}
$one = & $scriptPath -OutputFormat Object -Samples 1
$zero = & $scriptPath -OutputFormat Object -TraceSeed 0
for ($i=0; $i -lt $one.Count; $i++) {
    if ($one[$i].Satisfaction -ne $zero[$i].Satisfaction -or $one[$i].Turns -ne $zero[$i].Turns) {
        throw "Seed zero replay failed at $i"
    }
}
'Balance OK: 246 scenarios, 2460000 visits, endings, reactions, special rates and replay'

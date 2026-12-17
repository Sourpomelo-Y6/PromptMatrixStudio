#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'NormalPlayV2Reactions.ps1')
$sim = Join-Path $PSScriptRoot 'SimulateNormalPlayV2.ps1'
function Assert-Reaction([bool]$Valid, [string]$Message) {
    if (!$Valid) { throw $Message }
}
function Get-Probe($Action, $Last, $Prior, $Reaction='normal', $Burden=10, $Stamina=6, $Intimacy=20, $Excitement=30, $Affinity=$false) {
    $state = @{ Stamina=$Stamina; Intimacy=$Intimacy; Excitement=$Excitement; Burden=$Burden }
    Get-TrialWeights $Action $state $Affinity $Last $Prior $Reaction
}
function Test-Distribution($Probe, $Expected, $Timing) {
    Assert-Reaction ($Probe.Timing -eq $Timing) "Timing $Timing"
    $roll = 0
    $i = 0
    foreach ($key in 'normal','favorable','eager','confused','refuse','down') {
        $weight = $Expected[$i++]
        Assert-Reaction ($Probe.Weights[$key] -eq $weight) "Weight $Timing $key"
        for ($j=0; $j -lt $weight; $j++) {
            Assert-Reaction ((Select-TrialReaction $Probe $roll) -eq $key) "Interval $Timing $key $roll"
            $roll++
        }
    }
    Assert-Reaction ($roll -eq $Probe.Total) "Total $Timing"
}
$direct = 'move_directly'
$match = 'match_partner'
$intense = 'move_intensely'
$feint = 'feint_stop'
$plain = Get-Probe $direct $direct $direct
$early = Get-Probe $feint $direct $match
$ready = Get-Probe $feint $direct $direct
$repeat = Get-Probe $feint $feint $feint
Test-Distribution $plain @(55,15,10,18,2,0) None
Test-Distribution $early @(45,10,15,26,4,0) Unprepared
Test-Distribution $ready @(45,10,55,11,4,0) Prepared
Test-Distribution $repeat @(45,10,5,46,14,0) Repeated
Test-Distribution (Get-Probe $feint $match $match confused) @(45,10,15,26,4,0) Blocked
Test-Distribution (Get-Probe $feint $intense $intense eager 40) @(45,10,15,41,14,0) Blocked
Test-Distribution (Get-Probe $feint $match $match favorable 39) @(45,10,55,11,4,0) Prepared
Test-Distribution (Get-Probe $intense $null $null normal 69 3 39 49) @(35,5,25,45,15,0) None
Test-Distribution (Get-Probe $intense $null $null normal 70 2 40 50) @(35,20,40,55,40,15) None
Test-Distribution (Get-Probe $match $direct $null confused 0 8 0 0 $true) @(55,50,5,0,1,0) None
foreach ($roll in -1,125) {
    $failed = $false
    try { $null = Select-TrialReaction $ready $roll } catch { $failed = $_.Exception.Message -eq 'Roll outside reaction range' }
    Assert-Reaction $failed "Invalid roll $roll"
}

# Run actual commands for each of the six effects. A high burden allows down.
$expectedEffects = @{
    normal=@(0,0,0); favorable=@(10,0,-5); eager=@(0,15,0)
    confused=@(-5,-5,10); refuse=@(-10,-15,20); down=@(0,-30,30)
}
$seen = @{}
$probe = Get-Probe $direct $null $null normal 70 8 20 30
for ($i=0; $i -lt 256; $i++) {
    $seed = [uint32]($i * 16777216L)
    $key = (Get-TrialDraw $probe $seed).Reaction
    if ($seen.ContainsKey($key)) { continue }
    $seen[$key] = $true
    $run = & $sim -Reactions -Seed $seed -Actions "$direct,$match" -Intimacy 20 -Excitement 30 -Burden 70 -OutputFormat Object
    $turn = $run.Turns[0]
    $effect = $expectedEffects[$key]
    Assert-Reaction ($turn.Draw.Reaction -eq $key -and $turn.After.Intimacy -eq (30+$effect[0]) -and
        $turn.After.Excitement -eq (45+$effect[1]) -and $turn.After.Burden -eq [Math]::Min(100,75+$effect[2])) "State $key"
    if ($key -eq 'down') {
        Assert-Reaction ($run.Stop -eq 'Down' -and $run.Unplayed.Count -eq 1 -and $run.FinalSeed -eq $turn.Draw.NextSeed) 'Down'
    }
}
Assert-Reaction ($seen.Count -eq 6) 'Missing reaction'
$blocked = & $sim -Reactions -Actions $intense -Stamina 1 -OutputFormat Object
Assert-Reaction ($blocked.FinalSeed -eq 1077 -and !$blocked.Turns.Count) 'Unplayed action consumed RNG'
$trace = & $sim -Reactions -Actions "$direct,$direct,$feint,$feint" -Seed 0 -OutputFormat Json | ConvertFrom-Json
Assert-Reaction (($trace.Turns.Draw.Roll -join ',') -eq '23,27,102,90' -and
    ($trace.Turns.Draw.Reaction -join ',') -eq 'normal,normal,eager,confused' -and
    $trace.Turns[2].Draw.Percent.eager -eq 44 -and $trace.Turns[2].Draw.Timing -eq 'Prepared' -and $trace.Turns[3].Draw.Timing -eq 'Repeated') 'Seed 0 trace'
$high = & $sim -Reactions -Actions "$intense,$intense" -Burden 70 -OutputFormat Object
Assert-Reaction ($high.Turns[0].Draw.NextSeed -eq 2806597648L -and $high.FinalSeed -eq 4151180335L -and
    $high.Stop -eq 'Down') 'LCG reference'
$affinity = & $sim -Reactions -Actions $direct -Affinity -Seed 4294967295 -OutputFormat Object
Assert-Reaction ($affinity.Turns[0].Draw.Weights.favorable -eq 25 -and $affinity.FinalSeed -eq 1012239698) 'Affinity and max seed'
'6 reactions, intervals, timing, thresholds, state changes and seed checks OK'

# Compare the third action with an identical first two turns and seed.
$rows = foreach ($i in 0..255) {
    $seed = [uint32]($i * 16777216L)
    $control = & $sim -Reactions -Seed $seed -Actions "$direct,$direct,$direct" -OutputFormat Object
    $trial = & $sim -Reactions -Seed $seed -Actions "$direct,$direct,$feint" -OutputFormat Object
    $third = $trial.Turns[2].Draw
    Assert-Reaction ($control.FinalSeed -eq $trial.FinalSeed -and
        ($control.Turns[1].After | ConvertTo-Json -Compress) -eq ($trial.Turns[1].After | ConvertTo-Json -Compress)) "Pair $seed"
    foreach ($run in $control,$trial) {
        $step = $run.Turns[2]
        [pscustomobject]@{
            Timing=$third.Timing; Action=$step.Action
            Eager=[int]($step.Draw.Reaction -eq 'eager')
            Adverse=[int]($step.Draw.Reaction -in 'confused','refuse','down')
            Excitement=$step.Delta.Excitement; Burden=$step.Delta.Burden
        }
    }
}
$summary = foreach ($group in ($rows | Group-Object Timing,Action)) {
    $items = $group.Group
    [pscustomobject]@{
        Timing=$items[0].Timing; Action=$items[0].Action; N=$items.Count
        Eager=($items | Measure-Object Eager -Sum).Sum
        Adverse=($items | Measure-Object Adverse -Sum).Sum
        Excitement=[Math]::Round(($items | Measure-Object Excitement -Average).Average,2)
        Burden=[Math]::Round(($items | Measure-Object Burden -Average).Average,2)
    }
}
$prepared = @($summary | Where-Object Timing -eq 'Prepared')
$tactic = $prepared | Where-Object Action -eq $feint
$baseline = $prepared | Where-Object Action -eq $direct
Assert-Reaction ($summary.Count -eq 4 -and $tactic.Eager -gt $baseline.Eager -and
    $tactic.Excitement -gt $baseline.Excitement -and $tactic.Adverse -lt $baseline.Adverse) 'Prepared feint advantage'
$summary | Format-Table -AutoSize

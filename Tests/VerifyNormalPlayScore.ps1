#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$p = Join-Path $PSScriptRoot 'SimulateNormalPlayScore.ps1'
function Assert-Score([bool]$ok, [string]$label) {
    if (!$ok) { throw "Score trial: $label" }
}
$both = & $p -Order IMIMC -Affinity -Seed 387276917 -Manual -OutputFormat Json | ConvertFrom-Json
Assert-Score ($both.End -eq 'Stamina' -and $both.Steps[4].Special -eq 'capture_and_open' -and
    $both.Points.Special -eq 18 -and $both.Points.Ending -eq -2 -and $both.Points.Total -eq 96 -and
    $both.FlatTotal -eq 90) 'Simultaneous takes a single bonus on exhaustion'
$separate = & $p -Order IMIMC -Affinity -Seed 387276917 -OpenChance 100 -OutputFormat Object
Assert-Score ($separate.Points.Special -eq 14 -and $separate.Points.Ending -eq -8 -and
    $separate.Points.Total -eq 86) 'Separate events'
$conflict = & $p -Order IMIMC -Affinity -Seed 2191876944 -OutputFormat Object
Assert-Score ($conflict.End -eq 'Refusal' -and $conflict.Steps[4].Special -eq 'capture_and_open' -and
    $conflict.Points.Special -eq 0 -and $conflict.Points.Total -eq 53) 'Refusal prevents special points'
$stop = & $p -Order III -Manual -Seed 0 -OutputFormat Object
$push = & $p -Order IIII -Seed 0 -OutputFormat Object
$ease = & $p -Order IIIMM -Seed 0 -OutputFormat Object
foreach ($alternative in $push,$ease) {
    Assert-Score ($alternative.Steps[2].Seed -eq $stop.Steps[2].Seed -and
        $alternative.Steps[2].After.Equals($stop.Steps[2].After)) 'Same branching state'
}
Assert-Score ($stop.End -eq 'Manual' -and $stop.Points.Burden -eq -14 -and $stop.Points.Ending -eq 0 -and
    $stop.Points.Total -eq 36 -and $stop.FlatTotal -eq 26) 'High burden'
Assert-Score ($push.End -eq 'Burden' -and $push.Points.Total -eq 14 -and
    $ease.End -eq 'Stamina' -and $ease.Points.Total -eq 39) 'Continue alternatives'
$cancel = & $p -Order '' -Manual -OutputFormat Object
$pending = & $p -Order M -OutputFormat Object
$locked = & $p -Order C -Manual -OutputFormat Object
foreach ($v in $cancel,$pending,$locked) { Assert-Score ($null -eq $v.Points -and $null -eq $v.FlatTotal) 'No bill' }
Assert-Score ($cancel.End -eq 'Cancelled' -and $pending.End -eq 'Pending' -and $locked.End -eq 'Blocked') 'Unscored states'
$immediate = & $p -Order IIMMM -Manual -OutputFormat Object
$recover = & $p -Order IIMMM -Recovery -OutputFormat Object
$invalid = & $p -Order III -Recovery -OutputFormat Object
Assert-Score ($immediate.End -eq 'Refusal' -and $immediate.Unplayed -eq 'MMM' -and $immediate.Points.Total -eq 8 -and
    $recover.End -eq 'TurnLimit' -and $recover.Points.Total -eq 46 -and $invalid.End -eq 'Blocked' -and
    $invalid.Steps.Count -eq 2) 'Refusal policies'
$step = [Trial7D.Step]::new()
$step.Turn = 5
$state = [Trial7D.State]::new()
$state.Burden = 100
$step.After = $state
$step.Reaction = 'down'
Assert-Score ([Trial7D.ScoreTrial]::Reason($step,$true) -eq 'Down') 'Down first'
$step.Reaction = 'refuse'
Assert-Score ([Trial7D.ScoreTrial]::Reason($step,$true) -eq 'Burden') 'Burden before refusal'
$state.Burden = 99
$step.After = $state
Assert-Score ([Trial7D.ScoreTrial]::Reason($step,$true) -eq 'Refusal') 'Refusal before exhaustion'
Assert-Score ([Trial7D.ScoreTrial]::Reason($step,$false) -eq 'Stamina') 'Exhaustion before limit'
foreach ($b in 0,30,31,50,69,70,99) {
    $penalty = [Trial7D.ScoreTrial]::Ending('Manual',$b,$false,$false)
    $expected = if ($b -le 31) {-10} elseif ($b -eq 50) {-5} elseif ($b -eq 69) {-1} else {0}
    Assert-Score ($penalty -eq $expected) "Manual burden $b"
}
$score = [Trial7D.Score]::new()
$score.Reactions = -50
Assert-Score ($score.Total -eq 0) 'Min'
$score.Reactions = 70
Assert-Score ($score.Total -eq 100) 'Max'
foreach ($aff in $false,$true) {
    $r = & $p -Affinity:$aff -Compare 10000 -OutputFormat Object
    $expected = if ($aff) { @(3754,357,356,2481,1275) } else { @(5123,170,170,3746,1827) }
    Assert-Score ($r.Eligible -eq $expected[0] -and $r.Simultaneous -eq $expected[1] -and
        $r.SimultaneousExhausted -eq $expected[2] -and $r.ForcedIntense -eq $expected[3] -and
        $r.ForcedRecovery -eq $expected[4] -and $r.ManualWins -eq $r.Eligible -and
        $r.RecoveryWins -gt 0 -and $r.RecoveryWins -lt $r.Eligible) "Paired runs $aff"
    "Affinity=$aff eligible=$($r.Eligible) manual=$($r.Manual) intense=$($r.Intense) recovery=$($r.Recovery)"
}
'Score trial OK'

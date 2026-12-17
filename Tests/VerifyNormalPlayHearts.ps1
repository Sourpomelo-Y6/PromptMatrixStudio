#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$scriptPath = Join-Path $PSScriptRoot 'SimulateNormalPlayHearts.ps1'
function Assert-Heart([bool]$Value, [string]$Label) {
    if (!$Value) { throw "Heart trial: $Label" }
}
foreach ($mode in 'After','Before') {
    foreach ($aff in $false,$true) {
        $rows = & $scriptPath -Timing $mode -Affinity:$aff -OutputFormat Object
        $special = @($rows | Where-Object Order -Match 'C$')
        Assert-Heart ($rows.Count -eq 1705 -and $special.Count -eq 341) 'Plan coverage'
        $pairs = @($special | Where-Object Together -gt 0 | Sort-Object Together -Descending)
        $expected = if ($mode -eq 'After') { 208 } else { 115 }
        $best = if ($aff) { 'IMIMC' } elseif ($mode -eq 'Before') { 'MIMIC' } else { 'IMMIC' }
        Assert-Heart ($pairs.Count -eq $expected -and $pairs[0].Order -eq $best) 'Ranking'
        Assert-Heart (!($special | Where-Object SeedTogether)) '1077'
        foreach ($row in $rows) {
            Assert-Heart ($row.Open -ge 0 -and $row.Open -le 1.00000001 -and $row.Reached -le 1.00000001 -and
                $row.Together -ge 0 -and $row.Together -le $row.Capture + 1e-10 -and
                $row.Together -le $row.Open + 1e-10 -and $row.Capture -le $row.Reached + 1e-10) $row.Order
            if ($row.Order.Length -lt 5) { Assert-Heart ($row.Together -eq 0) 'Early simultaneous' }
        }
        foreach ($key in 'Capture','Open','Together') {
            $valid = @($rows | Where-Object { $_.$key -gt 0 })
            $first = ($valid | ForEach-Object { $_.Order.Length } | Measure-Object -Minimum).Minimum
            $limit = if ($key -eq 'Capture') { 3 } elseif ($key -eq 'Together') { 5 } elseif ($mode -eq 'After') { 3 } else { 4 }
            Assert-Heart ($first -eq $limit) "First $key"
        }
        "$mode affinity=$aff best=$best together=$($pairs[0].Together)"
    }
}
$bounds = [Trial7D.HeartTrial]::new()
$state = [Trial7D.HeartTrial]::Start
$state.Stamina=2; $state.Excitement=80; $state.Burden=40
Assert-Heart ($bounds.CanCapture($state)) 'Capture threshold'
$state.Stamina=1
Assert-Heart (!$bounds.CanCapture($state)) 'Insufficient stamina'
$state.Stamina=2; $state.Excitement=79
Assert-Heart (!$bounds.CanCapture($state)) 'Excitement threshold'
$state.Excitement=80; $state.Burden=41
Assert-Heart (!$bounds.CanCapture($state)) 'Capture burden'
$state.Intimacy=70; $state.Burden=30
Assert-Heart ($bounds.CanOpen($state)) 'Opening threshold'
$state.Burden=31
Assert-Heart (!$bounds.CanOpen($state)) 'Opening burden'
$state.Burden=30; $state.Intimacy=69
Assert-Heart (!$bounds.CanOpen($state)) 'Intimacy threshold'

# Force chance extremes, earlier opening, repeated capture and insufficient conditions.
$forced = @{CaptureMin=0; OpenMin=0; OpenChance=100; Seed=0; OutputFormat='Object'}
$trial = & $scriptPath @forced -Order CC
Assert-Heart ($trial.Steps.Count -eq 1 -and $trial.Unplayed -eq 'C' -and
    $trial.Steps[0].Special -eq 'capture_and_open' -and $trial.Steps[0].After.Stamina -eq 6) 'Once only'
$early = & $scriptPath @forced -Order MCM
Assert-Heart (($early.Steps.Special -join ',') -eq 'open_heart,capture_heart,') 'Already opened'
$forced.OpenChance=0
$never = & $scriptPath @forced -Order C
Assert-Heart ($never.Steps[0].Special -eq 'capture_heart') 'Zero chance'
$locked = & $scriptPath -Order C -OutputFormat Object
Assert-Heart ($locked.Steps.Count -eq 0 -and $locked.Unplayed -eq 'C') 'Locked capture'
$uniform = & $scriptPath -OpenMin 0 -CaptureMin 0 -OutputFormat Object
$mc = $uniform | Where-Object Order -eq MC
Assert-Heart ([Math]::Abs($mc.Open - 0.75) -lt 1e-10 -and [Math]::Abs($mc.Together - 0.25) -lt 1e-10) 'First opening probability'

foreach ($aff in $false,$true) {
    $seed = if ($aff) { 387276917 } else { 2823943735 }
    $order = if ($aff) { 'IMIMC' } else { 'IMMIC' }
    $run = & $scriptPath -Order $order -Affinity:$aff -Seed $seed -Samples 10000 -OutputFormat Json | ConvertFrom-Json
    Assert-Heart ($run.Steps[4].Special -eq 'capture_and_open' -and $run.Steps[4].After.Stamina -eq 0 -and
        $run.Sample.ExampleSeed -eq $seed) 'Replay final simultaneous'
    $expected = if ($aff) { 357 } else { 157 }
    Assert-Heart ($run.Sample.Together -eq $expected) 'Seed-set measurement'
    foreach ($s in 0,1077,4294967295) {
        $base = & (Join-Path $PSScriptRoot 'SimulateNormalPlayV2.ps1') -Reactions -Affinity:$aff -Seed $s -Actions 'move_directly,move_directly,feint_stop,feint_stop,move_intensely' -OutputFormat Object
        $actual = & $scriptPath -Order DDFFI -Seed $s -Affinity:$aff -OutputFormat Object
        foreach ($i in 0..4) {
            $step = $actual.Steps[$i]
            $turn = $base.Turns[$i]
            Assert-Heart ($step.Seed -eq $turn.Draw.NextSeed -and $step.Reaction -eq $turn.Draw.Reaction) '7-D-3 RNG'
            foreach ($field in 'Stamina','Intimacy','Excitement','Burden') {
                Assert-Heart ($step.After.$field -eq $turn.After.$field) "7-D-3 $field"
            }
        }
    }
}
'Heart trial OK'

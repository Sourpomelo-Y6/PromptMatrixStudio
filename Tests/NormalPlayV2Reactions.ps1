# Simulation only. Cumulative intervals follow this order, independently of package order.
$reactionEffects = [ordered]@{
    normal    = @{ Name='通常';   Intimacy=0;  Excitement=0;   Burden=0 }
    favorable = @{ Name='好意的'; Intimacy=10; Excitement=0;   Burden=-5 }
    eager     = @{ Name='熱心';   Intimacy=0;  Excitement=15;  Burden=0 }
    confused  = @{ Name='戸惑い'; Intimacy=-5; Excitement=-5;  Burden=10 }
    refuse    = @{ Name='拒否';   Intimacy=-10; Excitement=-15; Burden=20 }
    down      = @{ Name='ダウン'; Intimacy=0; Excitement=-30; Burden=30 }
}

function Get-TrialWeights($Action, $State, [bool]$Affinity, $LastAction, $PreviousAction, $LastReaction) {
    $timing = 'None'
    $base = switch ($Action) {
        move_directly  { 55,15,10,18,2,0 }
        match_partner  { 55,25,5,14,1,0 }
        move_intensely { 35,5,25,30,5,0 }
        feint_stop     { 45,10,15,26,4,0 }
        default { throw "Unknown action $Action" }
    }
    $weights = [ordered]@{}
    $i = 0
    foreach ($key in $reactionEffects.Keys) { $weights[$key] = $base[$i++] }

    if ($Affinity) { $weights.favorable += 10; $weights.confused -= 5 }
    if ($State.Intimacy -ge 40) { $weights.favorable += 15 }
    if ($State.Excitement -ge 50) { $weights.eager += 15 }
    if ($State.Stamina -le 2) { $weights.confused += 10; $weights.refuse += 5 }
    if ($State.Burden -ge 40) { $weights.confused += 15; $weights.refuse += 10 }
    if ($State.Burden -ge 70) { $weights.refuse += 20; $weights.down += 15 }
    if ($LastReaction -eq 'confused' -and $Action -eq 'match_partner') {
        $weights.favorable += 15
        $weights.confused -= 10
    }
    if ($Action -eq 'feint_stop') {
        if ($LastAction -eq 'feint_stop') {
            $timing = 'Repeated'
            $weights.eager -= 10
            $weights.confused += 20
            $weights.refuse += 10
        } elseif ($LastAction -and $LastAction -eq $PreviousAction) {
            if ($State.Burden -lt 40 -and $LastReaction -in 'normal','favorable','eager') {
                $timing = 'Prepared'
                $weights.eager += 40
                $weights.confused -= 15
            } else { $timing = 'Blocked' }
        } else { $timing = 'Unprepared' }
    }
    $total = 0
    foreach ($key in $reactionEffects.Keys) {
        $weights[$key] = [Math]::Clamp($weights[$key], 0, 100)
        $total += $weights[$key]
    }
    if (!$total) { throw 'No reaction available' }
    [pscustomobject]@{ Weights=$weights; Total=$total; Timing=$timing }
}

function Select-TrialReaction($Distribution, [int]$Roll) {
    if ($Roll -lt 0 -or $Roll -ge $Distribution.Total) { throw 'Roll outside reaction range' }
    foreach ($key in $Distribution.Weights.Keys) {
        $Roll -= $Distribution.Weights[$key]
        if ($Roll -lt 0) { return $key }
    }
    throw 'Inconsistent reaction weights'
}

function Get-TrialDraw($Distribution, [uint32]$Seed) {
    # Use the same 32-bit LCG as rule v1. Products fit in Int64.
    $next = [uint32]((1664525L * $Seed + 1013904223L) % 4294967296L)
    $roll = [int](([long]$next * $Distribution.Total) -shr 32)
    $reaction = Select-TrialReaction $Distribution $roll
    $percent = [ordered]@{}
    foreach ($key in $Distribution.Weights.Keys) {
        $percent[$key] = [Math]::Round(100.0 * $Distribution.Weights[$key] / $Distribution.Total, 2)
    }
    [pscustomobject]@{
        Reaction=$reaction; Effect=$reactionEffects[$reaction]; Timing=$Distribution.Timing
        Weights=$Distribution.Weights; Percent=$percent; Total=$Distribution.Total; Roll=$roll
        Seed=$Seed; NextSeed=$next
    }
}

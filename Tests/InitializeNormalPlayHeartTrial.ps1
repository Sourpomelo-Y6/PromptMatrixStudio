# Dot-source from the trial entry points so the weight callback retains its inputs.
. (Join-Path $PSScriptRoot 'NormalPlayV2Actions.ps1')
. (Join-Path $PSScriptRoot 'NormalPlayV2Reactions.ps1')
if (!('Trial7D.HeartTrial' -as [type])) {
    $sources = 'NormalPlayHeartTrial.cs','NormalPlayScoreTrial.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
    Add-Type -Path $sources -CompilerOptions '/define:DEBUG','/optimize-'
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

#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$simulate = Join-Path $PSScriptRoot 'SimulateNormalPlayV2.ps1'
function Assert-Simulation([bool]$Valid, [string]$Message) {
    if (!$Valid) { throw $Message }
}

# Production IDs and the four published reference cells used in the baseline.
$models = Join-Path $repo 'PromptMatrixStudio/Models'
$actions = Get-Content (Join-Path $models 'InteractionType.cs') -Raw
$reactions = Get-Content (Join-Path $models 'InteractionReaction.cs') -Raw
foreach ($id in 'start','move_directly','match_partner','move_intensely','feint_stop','capture_heart','open_heart','capture_and_open') {
    Assert-Simulation ($actions.Contains('"' + $id + '"')) "Unknown action $id"
}
foreach ($id in 'normal','favorable','eager','refuse','confused','down') {
    Assert-Simulation ($reactions.Contains('"' + $id + '"')) "Unknown reaction $id"
}
$materials = Join-Path $repo 'Docs/MaterialComparison'
$match = Get-Content (Join-Path $materials 'MossThreeReactions/manifest.json') -Raw | ConvertFrom-Json
$intense = Get-Content (Join-Path $materials 'NormalPlay/scenes.json') -Raw | ConvertFrom-Json
foreach ($reaction in 'normal','confused') {
    $scene = @($match.scenes | Where-Object { $_.action_id -eq 'match_partner' -and $_.reaction_id -eq $reaction })
    $row = @($intense | Where-Object reaction_id -eq $reaction)
    Assert-Simulation ($scene.Count -eq 1 -and $row.Count -eq 1) "Missing sample $reaction"
    $variant = $scene[0].variants[0]
    foreach ($path in "MossThreeReactions/$($variant.image)", "NormalPlay/$($row[0].image)") {
        Assert-Simulation ((Get-Item -LiteralPath (Join-Path $materials $path)).Length -gt 0) $path
    }
    Assert-Simulation ($variant.dialogue.ja -and $variant.narration.ja -and $row[0].dialogue -and $row[0].narration) "Text $reaction"
}

# Exercise the actual shared v1 rules in memory. No application or package loader.
Add-Type -Path (Join-Path $repo 'UnityGame/Assets/PromptMatrixGame/Runtime/NormalPlaySession.cs') -CompilerOptions '/define:DEBUG','/optimize-'
$fixture = Get-Content (Join-Path $PSScriptRoot 'NormalPlayCases.json') -Raw | ConvertFrom-Json
$hasCell = [Func[string,string,bool]]{ $true }
$asset = [Func[string,string,PromptMatrixGame.Rules.NormalPlayAsset]]{
    [PromptMatrixGame.Rules.NormalPlayAsset]::new('mock','mock.png','台詞','描写')
}
$turnCount = 0
foreach ($case in $fixture.scenarios) {
    $preference = if ($case.matches) { 'A' } else { 'B' }
    $game = [PromptMatrixGame.Rules.NormalPlaySession]::new([string[]]@('A'),[string[]]@($preference),
        [string[]]@('match_partner','move_intensely'),$hasCell,$asset,$case.stamina,1077)
    foreach ($expected in $case.turns) {
        $turn = $null
        $failure = ''
        $ok = $game.TryPlay($expected.action,$game.History.Count,[ref]$turn,[ref]$failure)
        Assert-Simulation $ok "$($case.name) $failure"
        Assert-Simulation ($turn.Draw.NormalWeight -eq $expected.weight -and $turn.Draw.Roll -eq $expected.roll -and
            $turn.Draw.ReactionId -eq $expected.reaction -and $game.Stamina -eq $expected.remaining -and
            $game.Seed -eq [uint32]$expected.seed -and $game.End.ToString() -eq $expected.end) "$($case.name) turn $($turn.Number)"
        $turnCount++
    }
    if ($case.manual) {
        Assert-Simulation ($game.TryEnd($game.History.Count) -and $game.End.ToString() -eq 'Manual') $case.name
    }
}
foreach ($case in $fixture.boundaries) {
    try { $actual = [PromptMatrixGame.Rules.NormalPlayRules]::SelectReaction($case.roll,$case.normal,$case.confused) }
    catch [IO.InvalidDataException] { $actual = '' }
    Assert-Simulation ($actual -eq $case.reaction) "Reaction boundary $($case.roll)"
}
"v1 OK: $turnCount turns, $($fixture.boundaries.Count) boundaries, 4 sample cells"

function Invoke-Trial([string]$Sequence) { & $simulate -Actions $Sequence -OutputFormat Object }
$ids = 'move_directly','match_partner','move_intensely','feint_stop'
$effects = @(@(1,10,15,5),@(1,20,5,-15),@(2,5,30,20),@(1,5,15,5))
$counts = @{Stamina=0; TurnLimit=0; InsufficientStamina=0}
for ($code=0; $code -lt 1024; $code++) {
    $indices = @(0..4 | ForEach-Object { ($code -shr (2 * $_)) -band 3 })
    $sequence = $ids[$indices] -join ','
    $run = Invoke-Trial $sequence
    $values = @(8,0,0,0)
    $fields = 'Stamina','Intimacy','Excitement','Burden'
    $count = 0
    foreach ($index in $indices) {
        $effect = $effects[$index]
        if ($values[0] -lt $effect[0]) { break }
        $step = $run.Turns[$count]
        Assert-Simulation ($step.Action -eq $ids[$index] -and $step.Cost -eq $effect[0]) $sequence
        foreach ($i in 0..3) {
            $field = $fields[$i]
            $old = $values[$i]
            $change = if ($i -eq 0) { -$effect[0] } else { $effect[$i] }
            $values[$i] = [Math]::Min(100,[Math]::Max(0,$old + $change))
            Assert-Simulation ($step.Before.$field -eq $old -and $step.After.$field -eq $values[$i] -and
                $step.Delta.$field -eq ($values[$i] - $old)) "$sequence $field"
        }
        $count++
    }
    $reason = if (!$values[0]) { 'Stamina' } elseif ($count -eq 5) { 'TurnLimit' } else { 'InsufficientStamina' }
    $counts[$run.Stop]++
    Assert-Simulation ($run.Stop -eq $reason -and $run.Turns.Count -eq $count -and $run.Unplayed.Count -eq 5-$count) $sequence
}
$counts
$single = Invoke-Trial 'match_partner'
Assert-Simulation ($single.Stop -eq 'SequenceComplete' -and $single.Final.Burden -eq 0 -and
    $single.Turns[0].Delta.Burden -eq 0) 'Single action and burden floor'
$edges = & $simulate -Actions move_intensely -Stamina 1 -AllowOverspend -Intimacy 99 -Excitement 99 -Burden 99 -OutputFormat Object
Assert-Simulation ($edges.Final.Stamina -eq 0 -and $edges.Final.Intimacy -eq 100 -and $edges.Final.Excitement -eq 100 -and
    $edges.Final.Burden -eq 100 -and $edges.Turns[0].Delta.Stamina -eq -1) 'Clamp and overspend'
$blocked = & $simulate -Actions move_intensely -Stamina 1 -OutputFormat Object
Assert-Simulation ($blocked.Turns.Count -eq 0 -and $blocked.Final.Stamina -eq 1 -and $blocked.Stop -eq 'InsufficientStamina') 'Blocked'
$short = & $simulate -Actions ($ids -join ',') -Stamina 5 -TurnLimit 3 -OutputFormat Object
Assert-Simulation ($short.Stop -eq 'TurnLimit' -and $short.Unplayed[0] -eq 'feint_stop') 'Short mode'
$long = & $simulate -Actions (($ids + $ids) -join ',') -Stamina 12 -TurnLimit 8 -OutputFormat Json | ConvertFrom-Json
Assert-Simulation ($long.Turns.Count -eq 8 -and $long.Final.Stamina -eq 2) 'Long mode'
foreach ($bad in 'capture_heart','match_partner,','unknown','MOVE_DIRECTLY') {
    $rejected = $false
    try { $null = Invoke-Trial $bad } catch { $rejected = $_.Exception.Message -like '未対応の行動ID*' }
    Assert-Simulation $rejected "Invalid action $bad"
}
'v2 OK: 1024 sequences, bounds, overspend, 3/8 turns, JSON and invalid actions'

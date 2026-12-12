param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference = 'Stop'
$directory = Join-Path $Root 'ordered'
$package = [PromptMatrixStudio.Services.GamePackageStorage]::Load($directory)
$factory = [PromptMatrixStudio.Services.NormalPlayPackage]
$rules = [PromptMatrixGame.Rules.NormalPlayRules]
$fixture = Get-Content -LiteralPath (Join-Path $Root 'NormalPlayCases.json') -Raw | ConvertFrom-Json
$employee = $package.Scenes[0].CharacterId
$interaction = $package.Scenes[0].InteractionId
$customers = @($package.Characters | Where-Object CharacterType -eq 'customer_or_player')

function Assert-NormalPlay([bool]$condition, [string]$description) {
    if (-not $condition) { throw "Normal play: $description" }
}
function Start-NormalPlay([bool]$matches, [int]$stamina = 5) {
    $customer = $customers | Where-Object { ($_.PreferredFeatureIds.Count -gt 0) -eq $matches } | Select-Object -First 1
    $factory::Start($package, $directory, $employee, $customer.Id, $interaction, $stamina, 1077)
}
foreach ($scenario in $fixture.scenarios) {
    $session = Start-NormalPlay $scenario.matches $scenario.stamina
    Assert-NormalPlay ($session.Matches -eq $scenario.matches) $scenario.name
    $index = 0
    foreach ($expected in $scenario.turns) {
        $turn = $null; $message = $null
        Assert-NormalPlay ($session.TryPlay($expected.action, $index, [ref]$turn, [ref]$message)) "$($scenario.name): $message"
        $index++
        $scene = $package.Scenes | Where-Object { $_.ActionId -ceq $expected.action -and $_.ReactionId -ceq $expected.reaction }
        $variant = $scene.Variants[0]
        Assert-NormalPlay ($turn.Number -eq $index -and $session.History.Count -eq $index -and
            $turn.Draw.NormalWeight -eq $expected.weight -and $turn.Draw.ConfusedWeight -eq (100 - $expected.weight) -and
            $turn.Draw.Roll -eq $expected.roll -and $turn.Draw.ReactionId -ceq $expected.reaction -and
            $session.Seed -eq [uint32]$expected.seed -and $session.Stamina -eq $expected.remaining -and
            $session.End.ToString() -ceq $expected.end -and $turn.Asset.CandidateId -ceq $variant.Id -and
            $turn.Asset.Dialogue -ceq $variant.Dialogue['ja'] -and $turn.Asset.Narration -ceq $variant.Narration['ja']) "$($scenario.name) turn $index"
        Assert-NormalPlay (-not $session.TryPlay($expected.action, ($index - 1), [ref]$turn, [ref]$message) -and
            $session.History.Count -eq $index -and $session.Seed -eq [uint32]$expected.seed) 'Stale request cannot commit twice'
    }
    if ($scenario.manual) {
        Assert-NormalPlay ($session.TryEnd($index) -and $session.End.ToString() -ceq 'Manual' -and
            $session.History.Count -eq $index -and $session.Stamina -eq 4 -and $session.Seed -eq 2806597648) 'Manual end retains state'
    }
}
foreach ($boundary in $fixture.boundaries) {
    if (-not $boundary.reaction) {
        try { $null = $rules::SelectReaction($boundary.roll, $boundary.normal, $boundary.confused) }
        catch { if ($_.Exception.GetBaseException() -is [IO.InvalidDataException]) { continue }; throw }
        throw 'Zero total accepted'
    }
    Assert-NormalPlay ($rules::SelectReaction($boundary.roll, $boundary.normal, $boundary.confused) -ceq $boundary.reaction) 'Draw interval'
}

$session = Start-NormalPlay $false
$turn = $null; $message = $null
Assert-NormalPlay ($session.TryPlay('match_partner', 0, [ref]$turn, [ref]$message)) 'First turn'
$image = $turn.Asset.ImagePath
$source = [IO.File]::ReadAllBytes($image)
try {
    [IO.File]::WriteAllBytes($image, [byte[]](1, 2, 3))
    Assert-NormalPlay (-not $session.TryPlay('match_partner', 1, [ref]$turn, [ref]$message) -and
        $message.Contains('match_partner × confused') -and $session.History.Count -eq 1 -and
        $session.Seed -eq 2806597648 -and $session.Stamina -eq 4 -and $session.End.ToString() -ceq 'None') 'Corrupt image rolls back the turn'
}
finally { [IO.File]::WriteAllBytes($image, $source) }
Assert-NormalPlay ($session.TryPlay('match_partner', 1, [ref]$turn, [ref]$message) -and
    $turn.Draw.Roll -eq 96 -and $turn.Draw.ReactionId -ceq 'confused' -and $session.Seed -eq 4151180335 -and
    $session.Stamina -eq 3 -and $session.History.Count -eq 2) 'Retry retains the same outcome'
Assert-NormalPlay ($session.TryPlay('match_partner', 2, [ref]$turn, [ref]$message) -and
    $turn.Draw.Roll -eq 25 -and $session.End.ToString() -ceq 'TurnLimit') 'Retry does not advance the draw sequence'
$partialDirectory = Join-Path $Root 'partial'
$partial = [PromptMatrixStudio.Services.GamePackageStorage]::Load($partialDirectory)
$partialSession = $factory::Start($partial, $partialDirectory, $employee, $customers[0].Id, $interaction, 5, 1077)
Assert-NormalPlay ($partialSession.AvailableActions.Count -eq 1 -and $partialSession.AvailableActions[0] -ceq 'match_partner' -and
    -not $partialSession.TryPlay('move_intensely', 0, [ref]$turn, [ref]$message) -and $partialSession.Seed -eq 1077) 'Incomplete action is unavailable'
Write-Output 'WPF passed the shared normal play scenarios and asset rollback checks.'

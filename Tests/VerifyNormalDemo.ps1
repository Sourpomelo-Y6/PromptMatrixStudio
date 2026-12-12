param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference = 'Stop'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $Root 'normal-demo/characters.json'))
$demo = $vm.DemoPlay
$manifest = Join-Path $Root 'ordered/manifest.json'
$before = (Get-FileHash $manifest).Hash
$package = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
$oracleTurns = [Collections.Generic.List[object]]::new()
function Save-DemoTurn([string]$endReason) {
    $action = $demo.SelectedInteraction.Actions | Where-Object Name -ceq $demo.ResultAction
    $reaction = $demo.SelectedInteraction.Reactions | Where-Object Name -ceq $demo.ResultReaction
    $scene = $package.scenes | Where-Object { $_.action_id -ceq $action.Id -and $_.reaction_id -ceq $reaction.Id }
    $asset = $scene.variants[0]
    $oracleTurns.Add([ordered]@{
        character_id = $demo.SelectedEmployee.Id; customer_id = $demo.SelectedCustomer.Id
        interaction_type_id = $demo.SelectedInteraction.Id; action_id = $action.Id; reaction_id = $reaction.Id
        candidate_id = $demo.ResultCandidateId; dialogue = $demo.ResultDialogue; narration = $demo.ResultNarration
        image_sha256 = (Get-FileHash (Join-Path (Split-Path $manifest -Parent) $asset.image)).Hash.ToLowerInvariant()
        stamina = $demo.RemainingStamina; number = $demo.TurnCount; end_reason = $endReason
    })
}
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel = $window.Content
$tabs = $panel.Children | Where-Object { $_ -is [System.Windows.Controls.TabControl] } | Select-Object -First 1
$tab = $tabs.Items | Where-Object Header -eq 'デモプレイ'
$tabs.SelectedItem = $tab
$demo.ManifestPath = $manifest
$onClick = [System.Windows.Controls.Primitives.ButtonBase].GetMethod('OnClick', [Reflection.BindingFlags]'Instance,NonPublic')
$checks = [Collections.Generic.List[string]]::new()
function Assert-Demo([bool]$condition, [string]$description) {
    if (-not $condition) { throw "${description}: $($demo.Message)" }
    $checks.Add($description)
}
function Find-VisualButton($visual, [string]$caption) {
    if ($visual -is [System.Windows.Controls.Button] -and $visual.Content -ceq $caption) { return $visual }
    for ($index = 0; $index -lt [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($visual); $index++) {
        $button = Find-VisualButton ([System.Windows.Media.VisualTreeHelper]::GetChild($visual, $index)) $caption
        if ($null -ne $button) { return $button }
    }
}
function Click-Demo([string]$caption) {
    $panel.Measure([System.Windows.Size]::new(1450, 1100))
    $panel.Arrange([System.Windows.Rect]::new(0, 0, 1450, 1100))
    $panel.UpdateLayout()
    # Flush command requery and binding work against the offscreen visual tree.
    $window.Dispatcher.Invoke([Action]{}, [System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $button = Find-VisualButton $panel $caption
    if ($null -eq $button -or -not $button.IsEnabled -or $button.Visibility -ne 'Visible') {
        throw "Enabled button not found: $caption"
    }
    $onClick.Invoke($button, @())
}

try {
    Click-Demo '読込'
    Assert-Demo ($demo.IsChoosing -and $demo.IsNormalPlay -and $demo.CanStart -and $demo.AvailableActions.Count -eq 2) 'Version 2 loaded from the demo tab'
    Click-Demo '開始'
    Assert-Demo ($demo.IsPlaying -and $demo.RemainingStamina -eq 5 -and $demo.MatchingFeatures -eq 'なし') 'Session starts with full stamina'
    Click-Demo '相手に合わせる（消費体力 1）'
    Save-DemoTurn ''
    $image = $demo.ResultImage
    $candidate = $demo.ResultCandidateId
    Assert-Demo ($demo.IsShowingResult -and $demo.TurnCount -eq 1 -and $demo.ResultReaction -eq '戸惑い' -and
        $demo.RemainingStamina -eq 4 -and $null -ne $image -and $demo.ResultDialogue -and $demo.ResultNarration) 'First action shows its adopted result'
    Assert-Demo (-not $demo.PlayAction.CanExecute($demo.AvailableActions[0]) -and
        -not $demo.TryPlay($demo.AvailableActions[0]) -and -not $demo.FinishSession() -and $demo.TurnCount -eq 1) 'Result screen blocks double consumption'
    Click-Demo '読み終えた'
    Assert-Demo ($demo.IsPlaying -and -not $demo.AdvanceResult() -and $demo.TurnCount -eq 1) 'Reading advances the screen once'

    $variant = ($package.scenes | Where-Object { $_.action_id -eq 'match_partner' -and $_.reaction_id -eq 'confused' }).variants[0]
    $imagePath = Join-Path (Split-Path $manifest -Parent) $variant.image
    $bytes = [IO.File]::ReadAllBytes($imagePath)
    try {
        [IO.File]::WriteAllBytes($imagePath, [byte[]](1, 2, 3))
        Click-Demo '相手に合わせる（消費体力 1）'
        Assert-Demo ($demo.IsPlaying -and $demo.TurnCount -eq 1 -and $demo.RemainingStamina -eq 4 -and
            $demo.ResultImage -eq $image -and $demo.Message.Contains('match_partner × confused')) 'Missing result asset returns to selection without advancing'
    }
    finally { [IO.File]::WriteAllBytes($imagePath, $bytes) }
    Click-Demo '相手に合わせる（消費体力 1）'
    Assert-Demo ($demo.IsShowingResult -and $demo.TurnCount -eq 2 -and $demo.RemainingStamina -eq 3 -and
        $demo.ResultCandidateId -ceq $candidate) 'Retry shows the expected second result'
    Save-DemoTurn ''
    Click-Demo '読み終えた'
    Click-Demo '相手に合わせる（消費体力 1）'
    Assert-Demo ($demo.IsShowingResult -and $demo.TurnCount -eq 3 -and $demo.ResultReaction -eq '通常' -and
        $demo.RemainingStamina -eq 2) 'Final result remains visible until acknowledged'
    Click-Demo '読み終えた'
    Assert-Demo ($demo.IsFinished -and $demo.SessionStatus.Contains('手数上限') -and
        ($demo.HistorySummary -split [Environment]::NewLine).Count -eq 3) 'Turn-limit result shows history'
    Save-DemoTurn (($demo.SessionStatus -split '[（）]')[1])
    Click-Demo '同じ組でもう一度'
    Assert-Demo ($demo.IsPlaying -and $demo.TurnCount -eq 0 -and $demo.RemainingStamina -eq 5 -and
        $null -eq $demo.ResultImage -and -not $demo.HistorySummary) 'Replay clears results and resets stamina'
    Click-Demo '相手に合わせる（消費体力 1）'
    Assert-Demo ($demo.ResultCandidateId -eq $candidate -and $demo.ResultReaction -eq '戸惑い') 'Replay resets the seed too'
    Click-Demo '読み終えた'
    Click-Demo '交流を終える'
    Assert-Demo ($demo.IsFinished -and $demo.SessionStatus.Contains('手動終了') -and $demo.TurnCount -eq 1) 'Manual end preserves the history'

    Click-Demo '参加者を選び直す'
    $demo.SelectedCustomer = $demo.Customers | Where-Object { $_.PreferredFeatureIds.Count -gt 0 } | Select-Object -First 1
    Click-Demo '開始'
    Click-Demo '相手に合わせる（消費体力 1）'
    Assert-Demo ($demo.MatchingFeatures -eq '丁寧' -and $demo.ResultReaction -eq '通常') 'Changing customer recalculates affinity'
    Click-Demo '読み終えた'
    Click-Demo '激しく動かす（消費体力 2）'
    $intenseConfused = ($package.scenes | Where-Object { $_.action_id -eq 'move_intensely' -and $_.reaction_id -eq 'confused' }).variants[0].id
    Assert-Demo ($demo.ResultCandidateId -ceq $intenseConfused -and $demo.RemainingStamina -eq 2) 'The cost 2 button shows the intense confused candidate'
    Click-Demo '読み終えた'
    Click-Demo '激しく動かす（消費体力 2）'
    $intenseNormal = ($package.scenes | Where-Object { $_.action_id -eq 'move_intensely' -and $_.reaction_id -eq 'normal' }).variants[0].id
    Assert-Demo ($demo.IsShowingResult -and $demo.RemainingStamina -eq 0 -and
        $demo.ResultCandidateId -ceq $intenseNormal) 'Stamina zero still shows the final intense normal result'
    $panel.UpdateLayout()
    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new(1450, 1100, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($panel)
    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $capture = [IO.File]::Create((Join-Path $Root 'wpf-normal-result.png'))
    try { $encoder.Save($capture) } finally { $capture.Dispose() }
    Click-Demo '読み終えた'
    Assert-Demo ($demo.IsFinished -and $demo.SessionStatus.Contains('体力切れ')) 'Stamina takes priority over the turn limit'

    $demo.ManifestPath = Join-Path $Root 'partial/manifest.json'
    Click-Demo '読込'
    Assert-Demo ($demo.CanStart -and $demo.AvailableActions.Count -eq 1 -and
        $demo.MissingCells.Contains('激しく動かす × 戸惑い')) 'Partial package identifies the unavailable action cell'
    Assert-Demo ((Get-FileHash $manifest).Hash -eq $before) 'Demo leaves the manifest unchanged'
}
catch { Write-Output $_.Exception.ToString(); Write-Output $_.ScriptStackTrace; throw }
finally { $window.Close() }

@{configuration = 'Debug'; allPassed = $true; count = $checks.Count; checks = $checks} |
    ConvertTo-Json -Depth 4 | Set-Content (Join-Path $Root 'normal-demo-report.json') -Encoding utf8
@{turns = $oracleTurns.ToArray()} | ConvertTo-Json -Depth 5 |
    Set-Content (Join-Path $Root 'normal-wpf-oracle.json') -Encoding utf8
Write-Output "WPF normal demo passed $($checks.Count) assertions using the actual tab buttons."

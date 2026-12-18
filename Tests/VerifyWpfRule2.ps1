#requires -Version 7.0
param([switch]$Capture)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$root=Join-Path $repo ('TestResults/WpfRule2-'+[guid]::NewGuid().ToString('N'))
& (Join-Path $PSScriptRoot 'VerifyIndependentExport.ps1') -RunDirectory $root
$path=Join-Path $root 'v2-single/manifest.json'
$ids=@{D='move_directly';M='match_partner';I='move_intensely';F='feint_stop'}
$checks=[Collections.Generic.List[string]]::new()
function Confirm-Demo($ok,$name) {
    if (!$ok) { throw "$name failed" }
    $checks.Add($name)
}
function New-Play($seed,$file=$path) {
    $d=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new([uint32]$seed)
    Confirm-Demo ($d.TryLoad($file) -and $d.TryStart() -and $d.IsRuleV2) "start $seed $($d.Message)"
    return $d
}
function Get-Move($d,$code) {
    $d.AvailableActions | Where-Object Id -eq $ids[[string]$code]
}
function Invoke-Turn($d,$code) {
    $a=Get-Move $d $code
    Confirm-Demo ($d.PlayAction.CanExecute($a) -and $d.TryPlay($a) -and $d.IsShowingResult) "move $code"
    Confirm-Demo (!$d.TryPlay($a) -and !$d.FinishSession() -and $d.HistoryV2.Count -eq $d.TurnCount) 'no double commit'
}
$fixture=Get-Content (Join-Path $PSScriptRoot 'NormalPlayV2Cases.json') -Raw | ConvertFrom-Json
$seen=[Collections.Generic.HashSet[string]]::new()
foreach ($case in $fixture.cases) {
    $d=New-Play $case.seed
    for ($i=0;$i -lt $case.order.Length;$i++) {
        Invoke-Turn $d $case.order[$i]
        $s=$d.Rule2State
        $actual=$s.LastReaction,$s.Stamina,$s.Intimacy,$s.Excitement,$s.Burden,$s.Seed
        Confirm-Demo (($actual -join ',') -eq ($case.steps[$i] -join ',')) "$($case.order) step $i"
        $null=$seen.Add($s.LastReaction)
        $entry=$d.HistoryV2[$i]
        Confirm-Demo ($entry.Image -eq $d.ResultImage -and $entry.Lines[0].Text -eq $d.ResultDialogue -and
            $entry.Title.Contains($d.ResultReaction) -and $entry.Turn.After -eq $s -and $entry.Gauges.Count -eq 4) 'history'
        Confirm-Demo (($d.Gauges.Value -join ',') -eq ($actual[1..4] -join ',') -and $d.Gauges[0].Change -match '^-') 'gauges'
        Confirm-Demo ($d.AdvanceResult() -and !$d.AdvanceResult()) 'read once'
        if ($s.RecoveryOnly) {
            foreach ($code in 'D','I','F') {
                $a=Get-Move $d $code
                Confirm-Demo (!$d.PlayAction.CanExecute($a) -and !$d.TryPlay($a) -and $d.Rule2State -eq $s) 'recovery restriction'
            }
            Confirm-Demo ($d.Rule2Prompt -match '限定回復' -and $d.PlayAction.CanExecute((Get-Move $d 'M'))) 'recovery choice'
        }
    }
    Confirm-Demo ($d.IsFinished -and $d.Rule2State.End.ToString() -eq $case.end -and $d.HistorySummary.Contains($d.ResultAction)) $case.end
    Confirm-Demo ($d.ReplaySession() -and !$d.HistoryV2.Count -and !$d.ResultImage -and $d.RemainingStamina -eq 8 -and
        $d.Rule2State.Seed -eq $case.seed -and !$d.Rule2State.RecoveryUsed) 'replay'
}
Confirm-Demo ($seen.Count -eq 6) 'six reactions'
$d=New-Play 1950
Invoke-Turn $d D
Confirm-Demo ($d.AdvanceResult() -and $d.FinishSession() -and $d.Rule2State.End -eq 'Manual') 'end during recovery'
$d=New-Play 0 (Join-Path $root 'v2-partial/manifest.json')
Confirm-Demo ($d.Choices.Count -eq 4 -and @($d.Choices | Where-Object Hint -eq '素材なし').Count -eq 3) 'missing actions'
Invoke-Turn $d F
Confirm-Demo ($d.AdvanceResult() -and $d.Choices[3].Hint -match '連続') 'repeated feint'
$d=New-Play 0
foreach ($code in 'I','I','I','M') { Invoke-Turn $d $code; Confirm-Demo ($d.AdvanceResult()) 'advance' }
Confirm-Demo ($d.RemainingStamina -eq 1 -and !$d.TryPlay((Get-Move $d I)) -and $d.Choices[2].Hint -eq '体力不足') 'overspend'
Invoke-Turn $d M
Confirm-Demo ($d.AdvanceResult() -and $d.Rule2State.End -eq 'Stamina') 'final stamina'

# Add independent three-line partner text and narration to the in-memory test export.
$raw=Get-Content $path -Raw | ConvertFrom-Json
$cell=$raw.scenes | Where-Object { $_.action_id -eq 'match_partner' -and $_.reaction_id -eq 'normal' }
$key=@{action_id=$cell.action_id; reaction_id=$cell.reaction_id; interaction_type_id=$cell.interaction_type_id}
$raw.partner_dialogues=@($key+@{character_id=$raw.characters[1].character_id; lines=@(@{ja='p1'},@{ja='p2'},@{ja='p3'})})
$raw.narrations=@(
    ($key+@{character_id=$cell.character_id;position='before';lines=@(@{ja='before'})}),
    ($key+@{character_id=$cell.character_id;position='after';lines=@(@{ja='after'})})
)
$raw | ConvertTo-Json -Depth 20 | Set-Content $path
$d=New-Play 0
$images=Join-Path $root 'v2-single/images'
Rename-Item -LiteralPath $images -NewName 'temporarily-missing'
try {
    Confirm-Demo (!$d.TryPlay((Get-Move $d M)) -and !$d.HistoryV2.Count -and $d.Rule2State.Seed -eq 0 -and $d.IsPlaying) 'rollback'
} finally { Rename-Item -LiteralPath (Join-Path $root 'v2-single/temporarily-missing') -NewName 'images' }
foreach ($n in 1,2) {
    Invoke-Turn $d M
    $s=$d.Rule2State
    Confirm-Demo (($d.ResultLines.Text -join ',') -eq "p$n,before" -and $d.ContinueCaption -eq '次へ') 'partner page'
    Confirm-Demo ($d.AdvanceResult() -and $d.IsShowingResult -and $d.ResultLines[1].Text -eq 'after' -and
        $d.Rule2State -eq $s -and $d.ContinueCaption -eq '読み終えた') 'employee page'
    Confirm-Demo ($d.AdvanceResult() -and $d.IsPlaying) 'read both'
}
Confirm-Demo ($d.Choices[3].Hint -match '好機' -and $d.Choices[1].Hint -match '効果低下') 'timing hints'
Confirm-Demo ($d.HistoryV2[0].Lines.Count -eq 4 -and $d.HistoryV2[0].Lines[0].Text -eq 'p1' -and
    $d.HistoryV2[1].Lines[0].Text -eq 'p2') 'preserve adopted tracks'
Confirm-Demo ($d.FinishSession() -and $d.ReplaySession()) 'manual replay'
Invoke-Turn $d M
Confirm-Demo ($d.ResultLines[0].Text -eq 'p1') 'reset candidate'
$d.ResetParticipants()
Confirm-Demo ($d.IsChoosing -and !$d.HistoryV2.Count -and !$d.ResultImage) 'clear previous visit'

# Render the published "intense / confused" sample only in the temporary test package.
$sampleRoot=Join-Path $repo 'Docs/MaterialComparison/NormalPlay'
$sample=Get-Content (Join-Path $sampleRoot 'scenes.json') -Raw | ConvertFrom-Json | Where-Object reaction_id -eq 'confused'
$scene=$raw.scenes | Where-Object { $_.action_id -eq 'move_intensely' -and $_.reaction_id -eq 'confused' }
$scene.variants[0].image='images/intense-confused.png'
$scene.variants[0].dialogue.ja=$sample.dialogue
Copy-Item -LiteralPath (Join-Path $sampleRoot $sample.image) -Destination (Join-Path $images 'intense-confused.png')
$raw.narrations+=@{character_id=$scene.character_id; interaction_type_id=$scene.interaction_type_id;
    action_id=$scene.action_id; reaction_id=$scene.reaction_id; position='after'; lines=@(@{ja=$sample.narration})}
$raw | ConvertTo-Json -Depth 20 | Set-Content $path

# Invoke the real WPF buttons on a measured, off-screen demo tab.
$vm=[PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $root 'ui/characters.json'))
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content
$tabs=$panel.Children | Where-Object { $_ -is [Windows.Controls.TabControl] } | Select-Object -First 1
$tabs.SelectedItem=$tabs.Items | Where-Object Header -eq 'デモプレイ'
$demo=$vm.DemoPlay
$demo.ManifestPath=$path
$click=[Windows.Controls.Primitives.ButtonBase].GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic')
function Update-Tab {
    $panel.Measure([Windows.Size]::new(1400,950))
    $panel.Arrange([Windows.Rect]::new(0,0,1400,950))
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Save-DemoPreview($name) {
    if (!$Capture) { return }
    Update-Tab
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new(1400,950,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($panel)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream=[IO.File]::Create((Join-Path $root "$name.png"))
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
}
function Find-Control($node,$command,$action) {
    if ($node -is [Windows.UIElement] -and $node.Visibility -eq 'Collapsed') { return }
    if ($node -is [Windows.Controls.Button] -and $node.Command -eq $command -and
        (!$action -or ($node.CommandParameter -and $node.CommandParameter.Id -eq $action))) { return $node }
    for ($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node);$i++) {
        $found=Find-Control ([Windows.Media.VisualTreeHelper]::GetChild($node,$i)) $command $action
        if ($found) { return $found }
    }
}
function Invoke-Control($command,$action='') {
    Update-Tab
    $button=Find-Control $panel $command $action
    Confirm-Demo ($null -ne $button -and $button.IsEnabled) "enabled control $action"
    $click.Invoke($button,@())
}
try {
    Invoke-Control $demo.LoadPackage
    Invoke-Control $demo.Start
    Invoke-Control $demo.PlayAction $ids.I
    Confirm-Demo ($demo.ResultDialogue -eq $sample.dialogue -and $demo.ResultNarration -eq $sample.narration -and
        $demo.ResultImage.PixelWidth -gt 1 -and $demo.ResultReaction -eq '戸惑い') 'published artwork and dialogue'
    Save-DemoPreview 'result'
    Invoke-Control $demo.Continue
    Save-DemoPreview 'choice'
    Invoke-Control $demo.Finish
    Invoke-Control $demo.Replay
    foreach ($code in 'D','I') {
        Invoke-Control $demo.PlayAction $ids[$code]
        Invoke-Control $demo.Continue
    }
    Update-Tab
    Confirm-Demo ($demo.Rule2State.RecoveryOnly -and $demo.Rule2State.Burden -eq 35) 'UI limited recovery'
    foreach ($code in 'D','I','F','M') {
        $b=Find-Control $panel $demo.PlayAction $ids[$code]
        Confirm-Demo ($null -ne $b -and $b.IsEnabled -eq ($code -eq 'M')) "recovery button $code"
    }
    Invoke-Control $demo.PlayAction $ids.M
    Confirm-Demo ($demo.ContinueCaption -eq '次へ') 'UI two pages'
    Invoke-Control $demo.Continue
    Confirm-Demo ($demo.IsShowingResult -and $demo.ContinueCaption -eq '読み終えた') 'UI final page'
    Invoke-Control $demo.Continue
    Invoke-Control $demo.Finish
    Invoke-Control $demo.Replay
    foreach ($code in 'M','M','F','I','M') {
        Invoke-Control $demo.PlayAction $ids[$code]
        Confirm-Demo ($demo.IsShowingResult) 'actual WPF action'
        while ($demo.IsShowingResult) { Invoke-Control $demo.Continue }
    }
    Confirm-Demo ($demo.IsFinished -and $demo.HistoryV2.Count -eq 5) 'UI five turns'
    $expander=$window.FindName('DemoRule2History')
    $expander.IsExpanded=$true
    Update-Tab
    Confirm-Demo ($expander.Content.Content.Items.Count -eq 5) 'history controls'
    Invoke-Control $demo.Replay
    Invoke-Control $demo.Finish
    Confirm-Demo ($demo.Rule2State.End -eq 'Cancelled' -and !$demo.HistoryV2.Count) 'cancel replay'
    Invoke-Control $demo.ChooseParticipants
    Confirm-Demo ($demo.IsChoosing) 'select again'
} finally { $window.Close() }
"WPF rule 2 passed $($checks.Count) checks. $root"

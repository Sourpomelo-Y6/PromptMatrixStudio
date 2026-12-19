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
        $actual=$s.LastReaction,$s.Stamina,$s.Intimacy,$s.Excitement,$s.Burden,$d.HistoryV2[$i].Turn.ReactionSeed
        Confirm-Demo (($actual -join ',') -eq ($case.steps[$i] -join ',')) "$($case.order) step $i"
        if ($case.order -eq 'MMFIM' -and $i -eq 4) {
            Confirm-Demo ($s.Seed -eq 3893007059 -and $d.HistoryV2[$i].Turn.OpenRoll -eq 90) 'extra opening draw'
        }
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
$width=1400
$height=950
function Update-Tab {
    $panel.Measure([Windows.Size]::new($width,$height))
    $panel.Arrange([Windows.Rect]::new(0,0,$width,$height))
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Save-DemoPreview($name) {
    if (!$Capture) { return }
    Update-Tab
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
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
    foreach ($pair in @(@(0,'0～39点'),@(39,'0～39点'),@(40,'40～59点'),@(59,'40～59点'),
                        @(60,'60～79点'),@(79,'60～79点'),@(80,'80～100点'),@(100,'80～100点'))) {
        Confirm-Demo ([PromptMatrixGame.Rules.NormalPlayScoreV2]::FeeRange($pair[0]) -eq $pair[1]) "fee range $pair"
    }
    Confirm-Demo ($demo.Rule2FinishGuide.Contains('対象外') -and $demo.Rule2FinishLabel.Contains('料金なし')) 'cancel guide'
    Confirm-Demo ($demo.CaptureHint -match '素材不足') 'basic package only'
    Invoke-Control $demo.PlayAction $ids.I
    Confirm-Demo ($demo.ResultDialogue -eq $sample.dialogue -and $demo.ResultNarration -eq $sample.narration -and
        $demo.ResultImage.PixelWidth -gt 1 -and $demo.ResultReaction -eq '戸惑い') 'published artwork and dialogue'
    Save-DemoPreview 'result'
    Invoke-Control $demo.Continue
    Save-DemoPreview 'choice'
    $guide=$window.FindName('DemoRule2FinishGuide')
    $finish=$window.FindName('DemoRule2Finish')
    Confirm-Demo ($guide.Text.Contains('1/5 手分') -and $guide.Text.Contains('戻れません') -and $finish.Content.Contains('参考料金 80円')) 'manual guide'
    foreach ($size in '1024x768','1280x720','1400x900','1600x900','1920x1080') {
        $width,$height=[int[]]($size.Split('x'))
        Update-Tab
        $pt=$finish.TranslatePoint([Windows.Point]::new(0,0),$panel)
        Confirm-Demo ($pt.Y+$finish.ActualHeight -le $height+1 -and $guide.ActualHeight -gt 0 -and
            $pt.X+$finish.ActualWidth -le $width+1) "manual bounds $size $pt"
        Save-DemoPreview "manual-$size"
    }
    $width=1400
    $height=950
    Confirm-Demo ($demo.Rule2FinishLabel -match '参考料金 80円') 'manual estimate'
    Invoke-Control $demo.Finish
    Confirm-Demo ($demo.Rule2Prompt -match '参考料金 80円' -and $demo.Rule2Prompt -match '1/5') 'manual fee'
    Confirm-Demo ($demo.Rule2Prompt.Contains('0～39点の基本料金 400円 × 1/5手分')) 'manual basis'
    Save-DemoPreview 'manual-score'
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
    Confirm-Demo ($demo.Rule2Prompt -match '満足度 対象外　参考料金 0円') 'cancelled fee'
    Save-DemoPreview 'cancel-score'
    Invoke-Control $demo.ChooseParticipants
    Confirm-Demo ($demo.IsChoosing) 'select again'
    $expander.IsExpanded=$false
    $heartPath=Join-Path $root 'hearts-full/manifest.json'
    $heart=Get-Content $heartPath -Raw | ConvertFrom-Json
    $heart.features=@(@{feature_id='tea';name='Tea'})
    ($heart.characters | Where-Object name -eq 'Alice').feature_ids=@('tea')
    ($heart.characters | Where-Object name -eq 'guest').preferred_feature_ids=@('tea')
    $sampleArt=Join-Path $sampleRoot 'move-intensely-normal.png'
    foreach ($scene in $heart.scenes) {
        Copy-Item -LiteralPath $sampleArt -Destination (Join-Path $root "hearts-full/$($scene.variants[0].image)") -Force
    }
    $lines=@{capture_heart='ぴったり合いましたね！';open_heart='ふふっ、もう緊張しませんね。';capture_and_open='すごい、息がぴったりですね！';match_partner='次は、どんな動きですか？'}
    foreach ($scene in $heart.scenes) {
        if ($lines.ContainsKey($scene.action_id)) {
            $scene.variants[0].dialogue.ja=if ($scene.reaction_id -eq 'refuse') {'少し休ませてください。'} else {$lines[$scene.action_id]}
            $scene.variants[1].dialogue.ja='もう一度、合わせてみましょう。'
            $scene.variants[2].dialogue.ja='ゆっくり動かしてみますね。'
        }
    }
    foreach ($track in $heart.narrations) {
        if ($track.position -eq 'after') { $track.lines[0].ja='花音はゆっくりと手を下ろした。'
            $track.lines[1].ja='次の動きを待っている。'
            $track.lines[2].ja='手の位置を合わせた。' }
    }
    ($heart.characters | Where-Object name -eq 'Alice').name='花音'
    $heart | ConvertTo-Json -Depth 20 | Set-Content $heartPath
    $ids.C='capture_heart'
    foreach ($seed in 387276917,48,1077,601) {
        $width,$height=switch ($seed) {
            387276917 {1280,720}
            48 {1400,900}
            1077 {1600,900}
            601 {1024,768}
        }
        # Use the production seeded constructor with the tab's actual WPF controls.
        $demo=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new([uint32]$seed)
        $window.DataContext=[pscustomobject]@{DemoPlay=$demo}
        $demo.ManifestPath=$heartPath
        Invoke-Control $demo.LoadPackage
        Confirm-Demo $demo.IsRuleV2 $demo.Message
        $demo.SelectedCustomer=$demo.Customers | Where-Object Name -eq 'guest'
        Invoke-Control $demo.Start
        Update-Tab
        $c=$window.FindName('DemoRule2Capture')
        Confirm-Demo (!$c.IsEnabled -and $demo.CaptureHint -match '80' -and $demo.Rule2State.Matches) "initial C $seed"
        foreach ($code in 'I','M','I','M','C') {
            if ($code -eq 'C') {
                Update-Tab
                Confirm-Demo ($c.IsEnabled -and $demo.TogetherChance -eq ($seed -in 387276917,601)) "C available $seed"
                if ($seed -eq 387276917) {
                    Save-DemoPreview 'heart-choice'
                    $old=$demo.Rule2State
                    $scene=$heart.scenes | Where-Object { $_.action_id -eq 'capture_and_open' -and $_.reaction_id -eq 'normal' }
                    $file=Join-Path $root "hearts-full/$($scene.variants[0].image)"
                    $bytes=[IO.File]::ReadAllBytes($file)
                    try {
                        [IO.File]::WriteAllBytes($file,[byte[]]@(1,2,3))
                        Invoke-Control $demo.PlayAction $ids.C
                        Confirm-Demo ($demo.IsPlaying -and $demo.Rule2State -eq $old -and $demo.HistoryV2.Count -eq 4 -and
                            !$demo.Celebration -and $demo.Message -match '再試行') 'dedicated image retry'
                    } finally { [IO.File]::WriteAllBytes($file,$bytes) }
                }
            }
            Invoke-Control $demo.PlayAction $ids[$code]
            Update-Tab
            $t=$demo.HistoryV2[-1].Turn
            Confirm-Demo ($demo.IsShowingResult -and !$demo.TryPlay($demo.CaptureAction) -and
                $demo.Rule2State -eq $t.After -and $demo.ResultCandidateId -eq $t.Asset.CandidateId) "result $code"
            if ($t.SpecialId) {
                $expected=switch ($seed) {
                    387276917 {'同時発動'}
                    601 {'拒否'}
                    default {if ($code -eq 'M') {'心を開く'} else {'心をつかむ'}}
                }
                Confirm-Demo ($demo.ResultHeading -eq $expected -and $demo.HistoryV2[-1].Title.Contains($expected) -and
                    $demo.HistoryV2[-1].Lines.Count -eq 4 -and $demo.HistoryV2[-1].Image -eq $demo.ResultImage) "special $seed $code"
                if ($seed -eq 601) {
                    Confirm-Demo (!$demo.OpenStatus -and !$demo.Celebration -and $demo.HistorySummary.Contains('同時発動（評価対象外）') -and
                        $t.AssetActionId -eq 'capture_heart') 'refusal before celebration'
                } else {
                    Confirm-Demo ($demo.Celebration -eq $t.SpecialId -and $t.AssetActionId -eq $t.SpecialId) 'dedicated'
                }
                if ($code -eq 'M') { Confirm-Demo ($demo.ChangeSummary.Contains('負担度 -15')) 'clamped burden' }
                $zoom=$window.FindName('Rule2Zoom')
                $overlay=$window.FindName('DemoZoomOverlay')
                $history=$window.FindName('DemoHistoryToggle')
                $toggle=[Windows.Controls.Primitives.ToggleButton].GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic')
                $toggle.Invoke($zoom,@())
                Update-Tab
                Confirm-Demo ($demo.Zoomed -and $overlay.Visibility -eq 'Visible') 'zoom in'
                $toggle.Invoke($overlay,@())
                $toggle.Invoke($history,@())
                Update-Tab
                Confirm-Demo (!$demo.Zoomed -and $expander.IsExpanded -and $demo.Rule2State -eq $t.After) 'history without redraw'
                $toggle.Invoke($history,@())
            }
            Invoke-Control $demo.Continue
            Confirm-Demo ($demo.IsShowingResult -and $demo.Rule2State -eq $t.After -and $demo.PageLabel -eq '2 / 2') 'page without redraw'
            if ($t.SpecialId) { Save-DemoPreview "heart-$seed-$code" }
            Invoke-Control $demo.Continue
        }
        Confirm-Demo ($demo.IsFinished -and $demo.HistoryV2.Count -eq 5 -and $demo.Rule2State.Captured -and
            $demo.Rule2State.Opened -eq ($seed -ne 1077)) "finished $seed"
        $expectedSpecial=switch ($seed) {
            387276917 {'同時発動 +18'}
            48 {'心を開く・心をつかむ（別手） +14'}
            1077 {'心をつかむ +7'}
            601 {'同時発動（拒否・評価対象外）'}
        }
        Confirm-Demo ($demo.Rule2Prompt.Contains($expectedSpecial)) "score $seed $($demo.Rule2Prompt)"
        $engine=[PromptMatrixStudio.ViewModels.DemoPlayModel].GetField('sessionV2','Instance,NonPublic').GetValue($demo)
        $first=$second=$null
        Confirm-Demo ($engine.TryScore(5,[ref]$first) -and $engine.TryScore(5,[ref]$second) -and
            [object]::ReferenceEquals($first,$second) -and !$engine.TryScore(4,[ref]$second)) "reuse acknowledged score $seed"
        Update-Tab
        Confirm-Demo (!$demo.OpenStatus -and $window.FindName('DemoRule2Summary').Text -eq $demo.Rule2Prompt) "finished text $seed"
        Save-DemoPreview "summary-$seed"
        if ($seed -eq 387276917) {
            Update-Tab
            $summary=$window.FindName('DemoRule2Summary')
            Confirm-Demo ($summary.ActualHeight -gt 0 -and $summary.Text -match '満足度 96点　参考料金 700円' -and
                $summary.Text.Contains('同時発動 +18') -and $summary.Text.Contains('80～100点の基本料金 700円')) 'visible score and fee'
            Save-DemoPreview 'score-fee'
            foreach ($size in '1024x768','1280x720','1400x900','1600x900','1920x1080') {
                $width,$height=[int[]]($size.Split('x'))
                Update-Tab
                $origin=$summary.TranslatePoint([Windows.Point]::new(0,0),$panel)
                Confirm-Demo ($origin.X -ge 0 -and $origin.Y -ge 0 -and
                    $origin.X+$summary.ActualWidth -le $width+1 -and $origin.Y+$summary.ActualHeight -le $height+1 -and
                    $summary.ActualHeight -ge 5*$summary.FontSize -and $summary.Text.Contains('参考料金 700円')) "score bounds $size"
                Save-DemoPreview "score-$size"
            }
            $width=1920
            $height=1080
            $expander.IsExpanded=$true
            Save-DemoPreview 'heart-history'
            $expander.IsExpanded=$false
        }
        Invoke-Control $demo.Replay
        Confirm-Demo (!$demo.HistoryV2.Count -and !$demo.Rule2State.Opened -and !$demo.Rule2State.Captured -and
            !$demo.Celebration -and $demo.Rule2State.Seed -eq $seed) 'reset hearts'
    }
} finally { $window.Close() }
"WPF rule 2 passed $($checks.Count) checks. $root"

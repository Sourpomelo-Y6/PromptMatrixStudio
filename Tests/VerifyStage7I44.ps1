#requires -Version 7
param([string]$Baseline='I1-2e4e65eb3129')
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if($Baseline -notmatch '^I1-[a-f0-9]{12}$'){throw 'Invalid baseline'}
$repo=Split-Path $PSScriptRoot -Parent
$dir="$repo/TestResults/I44-$([guid]::NewGuid().ToString('N').Substring(0,12))"
New-Item -ItemType Directory "$dir/images"|Out-Null
Write-Host $dir
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path "$repo/PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll"
$source="$repo/TestResults/$Baseline/A/package"
$p=Get-Content "$source/manifest.json" -Raw|ConvertFrom-Json
foreach($id in 'A','B','C','D'){Copy-Item "$source/images/$id.png" "$dir/images"}
Copy-Item "$repo/Docs/MaterialComparison/NormalPlay/move-intensely-normal.png" "$dir/images/exit.png"
$p.rule_version=3
$c=$p.interaction_types|Where-Object interaction_type_id -eq C
$c.actions=@($c.actions|Where-Object id -ne start)
$c.name='ゆっくり動かす（手を合わせて呼吸を整えながら少しずつ動かす）'
foreach($field in 'scenes','narrations','partner_dialogues'){
    $p.$field=@($p.$field|Where-Object {$_.interaction_type_id -ne 'C' -or $_.action_id -ne 'start'})
}
$p.scope.cells=@($p.scope.cells|Where-Object {$_.interaction_type_id -ne 'C' -or $_.action_id -ne 'start'})
$p|Add-Member switch_outs @([ordered]@{image='images/exit.png';narration=@{ja='手を上げて、ここでいったん動きを止めた。'};interaction_type_id='A';character_id='staff'})
$file="$dir/manifest.json"
$p|ConvertTo-Json -Depth 16|Set-Content $file
$vm=[PromptMatrixStudio.ViewModels.MainWindowModel]::new("$dir/characters.json")
$d=$vm.DemoPlay
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content
$tabs=$panel.Children|Where-Object {$_ -is [Windows.Controls.TabControl]}|Select-Object -First 1
$tabs.SelectedItem=$tabs.Items|Where-Object Header -eq 'デモプレイ'
$checks=[Collections.Generic.List[string]]::new()
function Test-Step($ok,$label){
    if(!$ok){throw "$label $($d.Message) $($d.SwitchError)"}
    $checks.Add("$w $label")
}
function Update-Tab {
    [Windows.Input.CommandManager]::InvalidateRequerySuggested()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $panel.Measure([Windows.Size]::new($w,$h))
    $panel.Arrange([Windows.Rect]::new(0,0,$w,$h))
    $panel.UpdateLayout()
}
function Save-View($name){
    Update-Tab
    $img=[Windows.Media.Imaging.RenderTargetBitmap]::new($w,$h,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $img.Render($panel)
    $enc=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($img))
    $out=[IO.File]::Create("$dir/$w-$name.png")
    try{$enc.Save($out)}finally{$out.Dispose()}
}
$click=[Windows.Controls.Primitives.ButtonBase].GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic')
function Press-Button($name){
    Update-Tab
    $b=$window.FindName($name)
    Test-Step ($b.IsEnabled -and $b.ActualWidth -gt 0) $name
    $pos=$b.TranslatePoint([Windows.Point]::new(0,0),$panel)
    Test-Step ($pos.Y -ge 0 -and $pos.Y+$b.ActualHeight -le $h -and $pos.X -ge 0 -and $pos.X+$b.ActualWidth -le $w) "$name visible"
    $click.Invoke($b,@())
    Update-Tab
}
function Save-Trace($route){
    $game=$d.GetType().GetField('sessionV3',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($d)
    $rows=foreach($entry in $game.History){
        $a=$entry.After
        $frames=0
        if($entry.Action){$asset=$entry.Action.Asset.CandidateId}
        else{
            $item=$d.HistoryV2[$a.Turns-1]
            $frames=$item.Lines.Count
            $start=$p.scenes|Where-Object {$_.interaction_type_id -eq $entry.To -and $_.action_id -eq 'start' -and $_.reaction_id -eq 'normal'}
            $asset=if($start){$start.variants[0].id}else{'-'}
            if($start -and $item.Lines[-1].Text -cne $start.variants[0].dialogue.ja){throw 'Start text'}
        }
        $entry.Kind,$entry.From,$entry.To,($game.TurnLimit-$a.Turns),$a.Stamina,$a.Intimacy,$a.Excitement,$a.Burden,$a.Seed,$asset,$frames -join '|'
    }
    $rows+=($game.State.End,$game.Score.Total,$game.Score.Fee -join '|')
    $rows|Set-Content "$dir/$w-$route.txt"
}
function Invoke-Action {
    Test-Step ($d.TryPlay(($d.AvailableActions|Where-Object Id -eq match_partner))) 'Match'
    Add-Content "$dir/play.txt" "$w $($d.TurnCount) $($d.ResultCandidateId) $($d.Rule2State.Seed)"
    while($d.IsShowingResult){Press-Button DemoRule2Continue}
}
function Select-Target($id){
    Press-Button ChooseInteractionSwitch
    $list=$window.FindName('SwitchOptions')
    $item=$d.SwitchChoices|Where-Object {$_.Target.Id -eq $id}
    $list.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedItemProperty,$item)
    Update-Tab
    Test-Step ($d.SelectedSwitch.Target.Id -eq $id -and !($d.SwitchChoices|Where-Object {$_.Target.Id -eq 'D'}).Enabled) 'Choice'
}
try{
foreach($size in '1024x768','1280x720','1400x900','1600x900','1920x1080'){
    $w,$h=[int[]]($size.Split('x'))
    Test-Step ($d.TryLoad($file)) 'Load'
    $d.SelectedCustomer=$d.Customers|Where-Object Name -eq 佐藤
    $d.SelectedInteraction=$d.Interactions|Where-Object Id -eq A
    Test-Step ($d.TryStart()) 'Start'
    Invoke-Action
    Save-View actions
    $s=$d.Rule2State
    Select-Target B
    Save-View choices
    $d.BackToActions.Execute($null)
    Test-Step ($s -eq $d.Rule2State -and $d.IsPlaying) 'Back'
    Select-Target B
    $bad="$dir/images/B.png"
    $bytes=[IO.File]::ReadAllBytes($bad)
    try{
        [IO.File]::WriteAllBytes($bad,[byte[]]@(1,2))
        Press-Button CommitInteractionSwitch
        Test-Step ($s -eq $d.Rule2State -and $d.SwitchError -match '開始') 'Rollback'
        Save-View retry
    }finally{[IO.File]::WriteAllBytes($bad,$bytes)}
    Press-Button CommitInteractionSwitch
    $d.CommitSwitch.Execute($null)
    Test-Step ($d.PageLabel -match '1/2' -and $d.TurnCount -eq 2 -and $s.Seed -eq $d.Rule2State.Seed -and $s.Stamina -eq $d.RemainingStamina) 'Exit'
    $exitImage=$d.ResultImage
    Save-View exit
    Press-Button DemoRule2Continue
    Test-Step ($d.PageLabel -match '2/2' -and $d.ResultDialogue -match '候補1' -and $d.HistoryV2.Count -eq 2) 'Start B'
    Test-Step ($d.ResultImage -and $exitImage -and $d.ResultImage -ne $exitImage -and
        (Get-FileHash "$dir/images/exit.png").Hash -ne (Get-FileHash $bad).Hash) 'Distinct images'
    Save-View start
    Press-Button DemoRule2Continue
    Invoke-Action
    Select-Target C
    Press-Button CommitInteractionSwitch
    Test-Step (!$d.PageLabel -and !$d.ResultImage) 'Text only'
    Save-View last
    Press-Button DemoRule2Continue
    Invoke-Action
    Select-Target A
    Press-Button CommitInteractionSwitch
    Test-Step (!$d.PageLabel -and $d.ResultImage -and $d.ResultDialogue -match '候補1') 'Start only'
    Save-View single
    Press-Button DemoRule2Continue
    Invoke-Action
    Select-Target C
    Press-Button CommitInteractionSwitch
    Press-Button DemoRule2Continue
    Test-Step (!$d.ResultImage -and $d.PageLabel -match '2/2') 'Exit then text'
    Save-View text
    Press-Button DemoRule2Continue
    Invoke-Action
    Invoke-Action
    Test-Step ($d.IsFinished -and $d.HistoryV2.Count -eq 10) 'Finish'
    Test-Step ($d.Rule2Total -match '69点.*600円' -and $d.ResultCandidateId -eq 'C-match_partner-normal-2') 'Score and visit'
    $visits=($d.HistoryV2|Where-Object Turn|ForEach-Object {$_.Turn.Asset.CandidateId.Split('-')[-1]}) -join ','
    Test-Step ($visits -eq '1,1,1,1,1,2') 'Visit sequence'
    Save-Trace multiple
    Save-View score
    $tail=$window.FindName('DemoRule2History')
    $tail.IsExpanded=$true
    Update-Tab
    $tail.BringIntoView()
    $tail.Content.ScrollToEnd()
    Update-Tab
    if($tail.Content.VerticalOffset -lt $tail.Content.ScrollableHeight-1){throw 'History tail'}
    Save-View tail
    $tail.IsExpanded=$false
    Update-Tab
    Test-Step ($d.ReplaySession()) 'Replay'
    Invoke-Action
    Select-Target B
    Press-Button CommitInteractionSwitch
    Press-Button DemoRule2Continue
    Press-Button DemoRule2Continue
    Invoke-Action
    Select-Target A
    Press-Button CommitInteractionSwitch
    Press-Button DemoRule2Continue
    Test-Step ($d.SelectedInteraction.Id -eq 'A' -and $d.HistoryV2.Count -eq 4 -and $d.HistoryV2[1].SecondImage) 'A-B-A'
    Press-Button DemoRule2Finish
    Save-View confirm
    Test-Step ($d.EndQuestion -match '2/10') 'Two actions'
    $question=$d.EndQuestion
    $d.ConfirmEnd.Execute($null)
    Test-Step ($d.IsFinished -and $d.Rule2Total -match '参考料金 (\d+)円' -and $question.Contains("参考料金 $($Matches[1])円")) 'Manual fee'
    Add-Content "$dir/play.txt" "$w $($d.Rule2Total)"
    $history=$window.FindName('DemoRule2History')
    $history.IsExpanded=$true
    Update-Tab
    $history.BringIntoView()
    Save-View history
    $history.IsExpanded=$false
    Save-Trace return
    if(!$d.ReplaySession()){throw 'Fixed replay'}
    foreach($turn in 1..10){Invoke-Action}
    Save-Trace fixed
}
foreach($case in 'duplicate','unknown','outside'){
    $badPackage=[PromptMatrixStudio.Services.GamePackageStorage]::Load($dir)
    switch($case){
        duplicate {$badPackage.SwitchOuts.Add($badPackage.SwitchOuts[0])}
        unknown {$badPackage.SwitchOuts[0].InteractionId='unknown'}
        outside {$badPackage.SwitchOuts[0].Image='../outside.png'}
    }
    $rejected=$false
    try{[PromptMatrixStudio.Services.GamePackageStorage]::Validate($badPackage)}
    catch [IO.InvalidDataException] {$rejected=$true}
    if(!$rejected){throw $case}
    $checks.Add("Manifest $case")
}
$html='<meta charset="utf-8"><title>第7-I-4-4 WPF</title><style>body{background:#eee;font:16px sans-serif;margin:2%}img{width:100%}a{color:#064e43}</style><h1>交流切り替え・Debug WPF</h1>'
foreach($width in 1024,1280,1400,1600,1920){$html+=" <a href='#w$width'>$width</a> "}
foreach($width in 1024,1280,1400,1600,1920){
    $html+="<h2 id='w$width'>$width px</h2>"
    foreach($page in 'actions','choices','retry','exit','start','last','single','text','score','tail','confirm','history'){
        $html+="<p>$page</p><a href='$width-$page.png'><img loading='lazy' src='$width-$page.png'></a>"
    }
}
$html|Set-Content "$dir/index.html"
$checks|Set-Content "$dir/checks.txt"
"Passed $($checks.Count)"
}finally{$window.Close()}

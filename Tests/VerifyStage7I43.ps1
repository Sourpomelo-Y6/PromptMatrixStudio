#requires -Version 7.0
param()
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=Split-Path $PSScriptRoot -Parent
$dir="$repo/TestResults/I43-$([guid]::NewGuid().ToString('N').Substring(0,12))"
New-Item -ItemType Directory $dir | Out-Null
Write-Host $dir
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path "$repo/PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll"
$vm=[PromptMatrixStudio.ViewModels.MainWindowModel]::new("$dir/characters.json")
$e=$vm.DataExport
$e.OutputDirectory="$dir/packages"
$store=[PromptMatrixStudio.Services.CandidateStorage]::new("$dir/generated")
$checks=[Collections.Generic.List[string]]::new()
function Assert-Demo($ok,$label){
    if(!$ok){throw "$label $($e.SwitchMessage) $($e.AllInspection) $($vm.DemoPlay.Message)"}
    $checks.Add($label)
}
$vm.AddCharacter.Execute($null)
$staff=$vm.SelectedCharacter
$staff.Name='花音'
$staff.StudioRole='employee'
$vm.AddCharacter.Execute($null)
$vm.SelectedCharacter.Name='佐藤'
$vm.SelectedCharacter.StudioRole='customer'
$vm.SelectedCharacter=$staff
$sample="$repo/Docs/MaterialComparison/MossThreeReactions"
$types=@{}
foreach($name in 'A','B','C','D'){
    $vm.InteractionList.AddInteraction.Execute($null)
    $type=$vm.InteractionList.SelectedInteraction
    $type.Name=$name
    $types[$name]=$type
    foreach($a in $type.Actions){
        $a.Enabled=($name -ne 'D' -and $a.Id -eq 'match_partner') -or ($name -ne 'C' -and $a.Id -eq 'start')
    }
    $vm.InteractionList.SelectedInteraction=$null
    $vm.InteractionList.SelectedInteraction=$type
    foreach($cell in $vm.Matrix.Cells){
        $vm.Matrix.SelectedCell=$cell
        $target=$vm.Matrix.CaptureGenerationTarget()
        $store.SaveImage($target,[IO.File]::ReadAllBytes("$sample/A.png"))
        $vm.InteractionText.Current.Adoption=[PromptMatrixStudio.Models.AdoptedScene]@{
            CandidateId=$target.Id; Dialogue="$name-$($cell.Action.Id)"
        }
    }
}
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content
$tabs=$panel.Children | Where-Object {$_ -is [Windows.Controls.TabControl]} | Select-Object -First 1
$click=[Windows.Controls.Primitives.ButtonBase].GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic')
function Update-Tab {
    [Windows.Input.CommandManager]::InvalidateRequerySuggested()
    $panel.Measure([Windows.Size]::new(1400,950))
    $panel.Arrange([Windows.Rect]::new(0,0,1400,950))
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Press-Button($name){
    Update-Tab
    $b=$window.FindName($name)
    Assert-Demo ($b.IsEnabled -and $b.Command.CanExecute($null) -and $b.ActualWidth -gt 0) "$name width=$($b.ActualWidth) enabled=$($b.IsEnabled)"
    $click.Invoke($b,@())
    Update-Tab
}
try {
    $tabs.SelectedItem=$tabs.Items | Where-Object Header -eq 'データ出力'
    $e.UseIndependentText=$true
    $e.UseRuleVersion2=$true
    $window.FindName('SwitchEditor').IsExpanded=$true
    Update-Tab
    $window.FindName('RuleVersion3Export').SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$true)
    Assert-Demo ($e.UseRuleVersion3 -and !$e.UseRuleVersion2) 'Version selection'
    $e.SwitchEmployee=$staff
    $e.SwitchFrom=$types.A
    $e.SwitchTo=$types.B
    Assert-Demo ($e.TryPickExit("$sample/B.png") -and $e.StartText -eq 'B-start') 'Pick image and start'
    $e.ExitText='手を下ろした。'
    Press-Button SaveSwitchOut
    $e.SwitchFrom=$types.B
    Assert-Demo (!$e.ExitImage) 'Separate source'
    $e.SwitchFrom=$types.A
    Assert-Demo ($e.ExitImage -and $e.ExitText -eq '手を下ろした。') 'Reload'
    $e.PreviewSwitch.Execute($null)
    Assert-Demo ($e.PreviewFrame -eq $e.ExitImage) 'Preview first'
    $e.PreviewSwitch.Execute($null)
    Assert-Demo ($e.PreviewFrame -eq $e.StartImage) 'Preview second'
    Assert-Demo ($e.TryPrepareAll($true)) 'Export'
    $root=$e.LastExportDirectory
    $file="$root/manifest.json"
    $pkg=Get-Content $file -Raw|ConvertFrom-Json
    Assert-Demo ($pkg.rule_version -eq 3 -and $pkg.switch_outs.Count -eq 1 -and $pkg.scenes.Count -eq 36 -and
        $pkg.switch_outs[0].interaction_type_id -eq $types.A.Id) 'Manifest'
    $d=$vm.DemoPlay
    $tabs.SelectedItem=$tabs.Items|Where-Object Header -eq 'デモプレイ'
    Assert-Demo ($d.TryLoad($file) -and $d.IsRuleV3) 'Load'
    $d.SelectedInteraction=$d.Interactions|Where-Object Name -eq A
    Assert-Demo ($d.TryStart() -and $d.RemainingStamina -eq 17) 'Start'
    function Invoke-Match {
        Assert-Demo ($d.TryPlay($d.AvailableActions[0])) 'Match'
        while($d.IsShowingResult){Assert-Demo ($d.AdvanceResult()) 'Read action'}
    }
    function Open-Switch($to){
        Press-Button ChooseInteractionSwitch
        $list=$window.FindName('SwitchOptions')
        $item=$d.SwitchChoices | Where-Object {$_.Target.Name -eq $to}
        $list.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedItemProperty,$item)
        Update-Tab
        Assert-Demo ($d.ChoosingSwitch -and $d.SelectedSwitch.Target.Name -eq $to -and
            !($d.SwitchChoices|Where-Object {$_.Target.Name -eq 'D'}).Enabled) 'Target'
    }
    Invoke-Match
    $s=$d.Rule2State
    Open-Switch B
    $d.BackToActions.Execute($null)
    Assert-Demo ($d.Rule2State -eq $s -and $d.IsPlaying) 'Back'
    Open-Switch B
    $path="$root/$($pkg.switch_outs[0].image)"
    $bytes=[IO.File]::ReadAllBytes($path)
    try {
        [IO.File]::WriteAllBytes($path,[byte[]]@(1,2,3))
        Press-Button CommitInteractionSwitch
        Assert-Demo ($d.SwitchError -match '区切り' -and $d.Rule2State -eq $s -and $d.TurnCount -eq 1) 'Rollback'
    } finally { [IO.File]::WriteAllBytes($path,$bytes) }
    Press-Button CommitInteractionSwitch
    Assert-Demo ($d.ShowingSwitch -and $d.PageLabel -match '1/2' -and $d.ResultDialogue -eq '手を下ろした。' -and
        $d.TurnCount -eq 2 -and $d.Rule2State.Seed -eq $s.Seed -and $d.RemainingStamina -eq $s.Stamina) 'Exit frame'
    $d.CommitSwitch.Execute($null)
    Press-Button DemoRule2Continue
    Assert-Demo ($d.PageLabel -match '2/2' -and $d.ResultDialogue -eq 'B-start' -and $d.HistoryV2.Count -eq 2) 'Start frame'
    Press-Button DemoRule2Continue
    Invoke-Match
    Open-Switch A
    Press-Button CommitInteractionSwitch
    Assert-Demo ($d.ResultDialogue -eq 'A-start' -and !$d.PageLabel -and $d.TurnCount -eq 4) 'Start only'
    Press-Button DemoRule2Continue
    Invoke-Match
    Open-Switch C
    Press-Button CommitInteractionSwitch
    Press-Button DemoRule2Continue
    Assert-Demo (!$d.ResultImage -and $d.ResultDialogue -match 'Cを始める') 'Exit then text'
    Press-Button DemoRule2Continue
    Invoke-Match
    Open-Switch B
    Press-Button CommitInteractionSwitch
    Press-Button DemoRule2Continue
    Press-Button DemoRule2Finish
    Assert-Demo ($d.ConfirmingEnd -and $d.EndQuestion -match '4/10') 'Action count'
    $d.ConfirmEnd.Execute($null)
    Assert-Demo ($d.IsFinished -and $d.Rule2Prompt -match '4/10' -and $d.ReplaySession() -and
        $d.SelectedInteraction.Name -eq 'A' -and $d.TurnCount -eq 0) 'Score and replay'
    $e.RemoveExit.Execute($null)
    Assert-Demo ($e.TrySaveExit() -and $e.TryPrepareAll($true)) 'Unregister'
    $p=[PromptMatrixStudio.Services.GamePackageStorage]::Load($e.LastExportDirectory)
    Assert-Demo (!$p.SwitchOuts.Count -and (Test-Path "$sample/B.png")) 'Original preserved'
    Assert-Demo ($d.TryLoad("$($e.LastExportDirectory)/manifest.json")) 'Reload'
    $d.SelectedInteraction=$d.Interactions|Where-Object Name -eq A
    Assert-Demo ($d.TryStart()) 'Restart'
    Invoke-Match
    Open-Switch C
    Press-Button CommitInteractionSwitch
    Assert-Demo (!$d.ResultImage -and !$d.PageLabel -and $d.ResultAction -eq 'A → C') 'Text only'
    Press-Button DemoRule2Continue
    foreach($case in 'outside','duplicate','unknown','legacy'){
        $bad=[PromptMatrixStudio.Services.GamePackageStorage]::Load($root)
        switch($case){
            outside {$bad.SwitchOuts[0].Image='../outside.png'}
            duplicate {$bad.SwitchOuts.Add($bad.SwitchOuts[0])}
            unknown {$bad.SwitchOuts[0].InteractionId='unknown'}
            legacy {$bad.RuleVersion=2}
        }
        $rejected=$false
        try{[PromptMatrixStudio.Services.GamePackageStorage]::Validate($bad)}
        catch [IO.InvalidDataException] {$rejected=$true}
        Assert-Demo $rejected "Reject $case"
    }
    $checks | Set-Content "$dir/checks.txt"
    "Passed $($checks.Count) checks"
}finally{$window.Close()}

#requires -Version 7
# Reuse the 36-cell mock package and legacy WPF interaction checks.
. "$PSScriptRoot/VerifyStage7I43.ps1"
$legacy=$root
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content
$tabs=$panel.Children | Where-Object {$_ -is [Windows.Controls.TabControl]} | Select-Object -First 1
try {
    $tabs.SelectedItem=$tabs.Items | Where-Object Header -eq 'キャラクター一覧'
    Update-Tab
    $picker=$window.FindName('PersonalityPicker')
    $picker.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedValueProperty,'quiet')
    Update-Tab
    Assert-Demo ($staff.PersonalityId -eq 'quiet' -and $staff.SkillId -eq 'none') 'WPF no implicit change'
    Press-Button ApplyPersonality
    $picker.Parent.BringIntoView()
    Update-Tab
    $image=[Windows.Media.Imaging.RenderTargetBitmap]::new(1400,950,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($panel)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $stream=[IO.File]::Create("$dir/personality.png")
    try{$encoder.Save($stream)}finally{$stream.Dispose()}
    $vm.SelectedCharacter=$vm.Characters[1]
    Update-Tab
    Assert-Demo ($picker.Parent.Visibility -eq 'Collapsed') 'Hidden on customer'
    $vm.SelectedCharacter=$staff
    Update-Tab
} finally { $window.Close() }
Assert-Demo ($staff.SkillId -eq 'focus' -and $staff.ReactionStyleId -eq 'late') 'Preset'
$staff.SkillId='backup'
$staff.PersonalityNote='MOCK_ONLY_19D'
Assert-Demo ($vm.TrySave()) 'Save settings'
$staff.SkillId='start'
$staff.RestorePersonality.Execute($null)
Assert-Demo ($staff.SkillId -eq 'backup') 'Restore saved'
$copy=[PromptMatrixStudio.ViewModels.MainWindowModel]::new("$dir/characters.json")
Assert-Demo ($copy.Characters[0].SkillId -eq 'backup' -and $copy.Characters[0].PersonalityNote -eq 'MOCK_ONLY_19D') 'Reload settings'
$describe=$vm.InteractionText.GetType().GetMethod('DescribeScene',[Reflection.BindingFlags]'Static,NonPublic')
$vm.InteractionList.SelectedInteraction=$types.A
$cell=$vm.Matrix.Cells[0]
$prompt=$describe.Invoke($null,@($staff,$types.A,$cell,''))
Assert-Demo ($prompt.Contains('性格：おとなしい') -and $prompt.Contains('MOCK_ONLY_19D')) 'Generation input'
$staff.StudioRole='customer'
Assert-Demo (!$describe.Invoke($null,@($staff,$types.A,$cell,'')).Contains('MOCK_ONLY_19D')) 'Role exclusion'
$staff.StudioRole='employee'
Assert-Demo (!$e.TryPrepareAll($true) -and $e.AllInspection.Contains('個性')) 'Explicit legacy choice'
$e.OmitPersonality=$true
Assert-Demo ($e.TryPrepareAll($true)) 'Legacy export'
Assert-Demo (!(Get-Content "$($e.LastExportDirectory)/manifest.json" -Raw).Contains('personality_id')) 'No legacy fields'
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content
$tabs=$panel.Children | Where-Object {$_ -is [Windows.Controls.TabControl]} | Select-Object -First 1
try {
    $tabs.SelectedItem=$tabs.Items | Where-Object Header -eq 'データ出力'
    Update-Tab
    $window.FindName('PersonalityExport').SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$true)
    Update-Tab
    Assert-Demo ($e.IncludePersonality -and !$e.OmitPersonality) 'WPF version 5 option'
} finally { $window.Close() }
Assert-Demo ($e.TryPrepareAll($true)) 'Export v5'
$v5=$e.LastExportDirectory
$manifest="$v5/manifest.json"
$json=Get-Content $manifest -Raw
$pkg=[PromptMatrixStudio.Services.GamePackageStorage]::Load($v5)
Assert-Demo ($pkg.SchemaVersion -eq 5 -and $pkg.PersonalityVersion -eq 1 -and $pkg.Characters[0].SkillId -eq 'backup' -and !$json.Contains('MOCK_ONLY_19D')) 'Package privacy'
Assert-Demo ($vm.PackagePreview.TryLoad($manifest) -and $vm.PackagePreview.IsIndependent) 'Preview v5'
Assert-Demo ($d.TryLoad($manifest) -and $d.IsRuleV3) 'Demo v5'
$start=[PromptMatrixStudio.Services.NormalPlayPackage].GetMethod('StartV3',[Reflection.BindingFlags]'Static,NonPublic')
$employee=$pkg.Characters[0]
$employee.ReactionStyleId='early'
$employee.SkillId='start'
$play=$start.Invoke($null,@($pkg,$v5,$employee.Id,$pkg.Characters[1].Id,$pkg.Interactions[0].Id,[uint32]42,$null))
Assert-Demo ($play.TryPlay($play.Cursor,'match_partner') -eq 'None' -and
    $play.History[0].Personality.Transfer -eq 4 -and $play.History[0].Personality.ActivatedSkill -eq 'start') 'WPF personality transfer'
$cases=@()
foreach($case in 'unknown','missing','role','version','rule','style','old'){
    $bad=$json|ConvertFrom-Json
    switch($case){
        unknown {$bad.characters[0].skill_id='unknown'}
        missing {$bad.characters[0].PSObject.Properties.Remove('personality_id')}
        role {$bad.characters[1] | Add-Member skill_id backup}
        version {$bad.personality_version=2}
        rule {$bad.rule_version=2}
        style {$bad.characters[0].reaction_style_id='bad'}
        old {$bad.schema_version=4}
    }
    $folder="$dir/$case"
    New-Item -ItemType Directory $folder | Out-Null
    Copy-Item "$v5/images" $folder -Recurse
    $bad | ConvertTo-Json -Depth 30 | Set-Content "$folder/manifest.json"
    $rejected=$false
    try{[void][PromptMatrixStudio.Services.GamePackageStorage]::Load($folder)}
    catch [IO.InvalidDataException] {$rejected=$true}
    Assert-Demo $rejected "Reject personality $case"
    $cases+="$folder/manifest.json"
}
@("$legacy/manifest.json",$manifest)+$cases | Set-Content "$dir/paths.txt"
$checks | Set-Content "$dir/checks19D.txt"
"Passed $($checks.Count) checks, fixture $dir"

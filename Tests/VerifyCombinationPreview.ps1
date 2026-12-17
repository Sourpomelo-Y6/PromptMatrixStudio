$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Combination-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($model.Message)" } }
function Find-Control($root, $type, $value) {
    if ($root -is $type -and ($root.Content -eq $value -or [Windows.Automation.AutomationProperties]::GetName($root) -eq $value)) { return $root }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($root); $i++) {
        $found = Find-Control ([Windows.Media.VisualTreeHelper]::GetChild($root,$i)) $type $value
        if ($found) { return $found }
    }
}
$path = Join-Path $dir 'characters.json'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.InteractionText
foreach ($role in 'employee','employee','customer','customer','player','legacy') {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = "$role-$($vm.Characters.Count)"
    if ($role -eq 'legacy') { $vm.SelectedCharacter.CharacterType = 'customer_or_player' }
    else { $vm.SelectedCharacter.StudioRole = $role }
}
$vm.SelectedCharacter = $vm.Characters[0]
foreach ($name in 'tea','coffee') {
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = $name
}
$vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[0]
$store = [PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $dir 'generated'))
$candidate = $vm.Matrix.CaptureGenerationTarget()
$store.SaveImage($candidate,[IO.File]::ReadAllBytes((Join-Path $repo 'Docs/MaterialComparison/InteractionTypes/tea/images/001_001.png')))
$vm.ImageGallery.Refresh()
foreach ($i in 1..3) {
    $model.Current.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue="employee$i"})
    $model.NarrationEditors[0].Drafts[$i-1].Text = "before$i"
    $model.NarrationEditors[1].Drafts[$i-1].Text = "after$i"
    $vm.PartnerDialogue.Current.Drafts[$i-1].Text = "customer$i"
}
foreach ($editor in $model.NarrationEditors) { $editor.AdoptThree.Execute($null) }
Assert ($vm.ImageGallery.TryAdoptThreeDrafts()) 'Adopt without legacy narration'
$partners = $vm.PartnerDialogue
$partners.AdoptThree.Execute($null)
$partners.SelectedPartner = $partners.Partners[2]
$partners.Current.Drafts[0].Text = 'player'
$partners.AdoptOne.Execute($partners.Current.Drafts[0])
$partners.SelectedPartner = $partners.Partners[0]
Assert ($partners.TrySave()) 'Save partners'
$model.Current.TextDrafts[0].EmployeeDialogue = 'unadopted'
$model.NarrationEditors[0].Drafts[0].Text = 'unadopted'
$partners.Current.Drafts[0].Text = 'unadopted'
function Get-Hashes {
    foreach ($file in 'cell-texts.json','partner-dialogues.json') { (Get-FileHash (Join-Path $dir $file)).Hash }
}
$hashes = Get-Hashes
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
function Update-Panel {
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Select-Choice($name,$index) {
    $box = Find-Control $panel ([Windows.Controls.ComboBox]) $name
    $box.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,$index)
    Update-Panel
}
try {
    $panel = $window.Content
    $tabs = $panel.Children | Where-Object { $_ -is [Windows.Controls.TabControl] }
    $tabs.SelectedItem = $tabs.Items | Where-Object Header -eq '組み合わせ確認'
    $panel.Measure([Windows.Size]::new(1450,1100))
    $panel.Arrange([Windows.Rect]::new(0,0,1450,1100))
    Update-Panel
    $preview = $window.FindName('CombinationPanel').DataContext
    $image = Find-Control $panel ([Windows.Controls.Image]) '組み合わせの採用画像'
    $lines = Find-Control $panel ([Windows.Controls.ItemsControl]) '組み合わせの文章'
    $original = $image.Source
    Assert ($original.PixelWidth -gt 0 -and ($lines.Items.Text -join ',') -eq 'customer1,before1,employee1,after1') 'Adopted lines in order'
    Select-Choice '相手のセリフ' 1
    Select-Choice '発言前の描写' 2
    Select-Choice '従業員のセリフ' 1
    Select-Choice '発言後の描写' 2
    Assert (($lines.Items.Text -join ',') -eq 'customer2,before3,employee2,after3') 'Independent variants'
    Select-Choice '確認する相手' 1
    Assert (($lines.Items.Text -join ',') -eq 'before3,employee2,after3') 'Omit unadopted customer'
    Select-Choice '確認する相手' 2
    Assert ($image.Source -eq $original -and ($lines.Items.Text -join ',') -eq 'player,before3,employee2,after3') 'Player swap keeps image and selections'
    Assert (($lines.Items.Speaker -join ',') -eq 'player-5,発言前の描写,employee-1,発言後の描写') 'Speaker labels'
    $before = Find-Control $panel ([Windows.Controls.CheckBox]) '発言前の描写を表示'
    $after = Find-Control $panel ([Windows.Controls.CheckBox]) '発言後の描写を表示'
    $before.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$false)
    Update-Panel
    Assert (($lines.Items.Text -join ',') -eq 'player,employee2,after3') 'Hide only before'
    $after.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$false)
    Update-Panel
    Assert (($lines.Items.Text -join ',') -eq 'player,employee2') 'Hide narration'
    Select-Choice '確認する相手' 3
    Assert ($lines.Items.Count -eq 1 -and $lines.Items[0].Text -eq 'employee2') 'Employee only'
    Select-Choice '確認するセル' 1
    Assert (!$image.Source -and !$lines.Items.Count) 'Empty cell clears previous materials'
    Select-Choice '確認するセル' 0
    Select-Choice '確認する従業員' 1
    Assert (!$image.Source -and !$lines.Items.Count) 'Employee isolation'
    Select-Choice '確認する従業員' 0
    Assert ($image.Source.PixelWidth -gt 0) 'Return to adopted image'
    Select-Choice '確認する交流' 1
    Assert (!$image.Source -and !$lines.Items.Count) 'Interaction isolation'
    Assert ($vm.SelectedCharacter -eq $vm.Characters[0] -and $partners.SelectedPartner -eq $partners.Partners[0] -and $vm.InteractionList.SelectedInteraction.Name -eq 'tea') 'Authoring selections unchanged'
    $imagePath = $store.ImagePath($candidate)
    [IO.File]::Move($imagePath, $imagePath + '.offline')
    Select-Choice '確認する交流' 0
    Assert (!$image.Source -and $preview.Message -match '採用素材を確認できません' -and $lines.Items[0].Text -eq 'employee1') 'Missing image keeps text and explains failure'
    [IO.File]::Move($imagePath + '.offline', $imagePath)
    Assert (!(Compare-Object $hashes (Get-Hashes))) 'Files unchanged'
    Assert ($model.Current.Adoption.Dialogue -eq 'employee1' -and $model.Current.BeforeSpeech.Adopted[0] -eq 'before1' -and $partners.Current.Adopted[0] -eq 'customer1') 'Adoptions unchanged'
} finally { $window.Close() }
'Combination preview checks passed'

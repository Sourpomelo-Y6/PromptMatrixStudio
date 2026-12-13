$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Partner-' + [guid]::NewGuid().ToString('N'))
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
$model = $vm.PartnerDialogue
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
$vm.InteractionText.Current.CustomerDialogue = 'original'
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
try {
    $panel = $window.Content
    $tabs = $panel.Children | Where-Object { $_ -is [Windows.Controls.TabControl] }
    $tabs.SelectedItem = $tabs.Items | Where-Object Header -eq '相手のセリフ'
    $panel.Measure([Windows.Size]::new(1450,1100))
    $panel.Arrange([Windows.Rect]::new(0,0,1450,1100))
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $vm.InteractionText.TextModels.Add('shared-model')
    $models = Find-Control $panel ([Windows.Controls.ComboBox]) '相手のセリフ生成モデル'
    $models.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,0)
    Assert ($vm.InteractionText.TextModel -eq 'shared-model') 'Shared model selection'
    $generate = Find-Control $panel ([Windows.Controls.Button]) 'このセルの空欄を生成'
    Assert ($generate.Command -eq $model.Generate -and $generate.Command.CanExecute($null)) 'Generate binding'
    $batch = Find-Control $panel ([Windows.Controls.Button]) 'この交流の空欄を一括生成・再開'
    $stop = Find-Control $panel ([Windows.Controls.Button]) '生成を中断'
    Assert ($batch.Command -eq $model.GenerateBatch -and $stop.Command -eq $model.StopGeneration) 'Batch controls'
    $box = $window.FindName('PartnerBox')
    Assert ($box.Items.Count -eq 3 -and $box.SelectedItem -eq $vm.Characters[2]) 'Role filter'
    $inputBox = Find-Control $panel ([Windows.Controls.TextBox]) '相手のセリフ候補'
    $inputBox.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'A1')
    $button = Find-Control $panel ([Windows.Controls.Button]) 'この1案を採用'
    Assert ($button.Command.CanExecute($button.CommandParameter)) 'Button binding'
    $button.Command.Execute($button.CommandParameter)
    Assert ($model.Current.Adopted[0] -eq 'A1') 'Single adoption'
    $box.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,1)
    Assert ($model.SelectedPartner -eq $vm.Characters[3] -and !$model.Current.Drafts[0].Text) 'Switch customer'
    $model.Current.Drafts[0].Text = 'B1'
    $model.AdoptOne.Execute($model.Current.Drafts[0])
    Assert ($vm.InteractionText.Current.CustomerDialogue -eq 'original') 'Employee isolation'
} finally { $window.Close() }
$model.SelectedPartner = $model.Partners[2]
for ($i=0; $i -lt 3; $i++) { $model.Current.Drafts[$i].Text = "P$i" }
$model.AdoptThree.Execute($null)
$model.Current.Drafts[1].Text = ' P0 '
$model.AdoptThree.Execute($null)
Assert (($model.Current.Adopted -join ',') -eq 'P0,P1,P2') 'Duplicate rejection and adoption snapshot'
$model.Current.Drafts[1].Text = 'edited'
$vm.SelectedCharacter = $vm.Characters[1]
Assert ($model.Current.Drafts[1].Text -eq 'edited') 'Reusable across employees'
foreach ($index in 1,6) {
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$index]
    Assert (!$model.Current.Drafts[0].Text) 'Separate action or reaction'
    $model.Current.Drafts[0].Text = "Cell$index"
}
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[1]
Assert (!$model.Current.Drafts[0].Text) 'Separate interaction'
$model.Current.Drafts[0].Text = 'Coffee'
Assert ($model.TrySave()) 'Save'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.PartnerDialogue
Assert ($model.Current.Adopted[0] -eq 'A1') 'Reload customer A'
$model.SelectedPartner = $model.Partners[1]
Assert ($model.Current.Adopted[0] -eq 'B1') 'Reload customer B'
$model.SelectedPartner = $model.Partners[2]
Assert ($model.Current.Drafts[1].Text -eq 'edited' -and $model.Current.Adopted[1] -eq 'P1') 'Reload player'
$model.ClearAdoption.Execute($null)
foreach ($index in 1,6) {
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$index]
    Assert ($model.Current.Drafts[0].Text -eq "Cell$index") 'Reload cell'
}
Assert ($model.TrySave()) 'Save clear'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.PartnerDialogue
$model.SelectedPartner = $model.Partners[2]
Assert ($model.Current.Adopted.Count -eq 0 -and $model.Current.Drafts[1].Text -eq 'edited') 'Clear keeps drafts'
$vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[1]
Assert ($model.Current.Drafts[0].Text -eq 'Coffee') 'Reload interaction'
$file = Join-Path $dir 'partner-dialogues.json'
[IO.File]::WriteAllText($file,'[null]')
$model = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path).PartnerDialogue
Assert (!$model.TrySave() -and [IO.File]::ReadAllText($file) -eq '[null]') 'Invalid input protected'
'Partner dialogue checks passed'

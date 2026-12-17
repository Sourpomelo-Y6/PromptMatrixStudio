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
$source = $vm.InteractionText.Current
$source.PlayerDialogue = 'direct player'
$source.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{CustomerDialogue='draft customer'; PlayerDialogue='draft player'})
$source.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
    CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='employee'; Narration='narration'
    CustomerDialogue=' A1 '; PlayerDialogue='adopted player'
    AdditionalText=@(
        [PromptMatrixStudio.Models.SceneTextDraft]@{CustomerDialogue='customer2'; PlayerDialogue='player2'; EmployeeDialogue='e2'; Narration='n2'; PreDialogueNarration='p2'}
        [PromptMatrixStudio.Models.SceneTextDraft]@{CustomerDialogue='customer3'; PlayerDialogue='player3'; EmployeeDialogue='e3'; Narration='n3'; PreDialogueNarration='p3'}
    )
}
Assert ($vm.InteractionText.TrySave()) 'Save source'
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
try {
    $panel = $window.Content
    $tabs = $panel.Children | Where-Object { $_ -is [Windows.Controls.TabControl] }
    $tabs.SelectedItem = $tabs.Items | Where-Object Header -eq '客・プレイヤーのセリフ'
    $window.FindName("LegacyPartnerPanel").IsExpanded = $true
    $panel.Measure([Windows.Size]::new(1450,1100))
    $panel.Arrange([Windows.Rect]::new(0,0,1450,1100))
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $refs = Find-Control $panel ([Windows.Controls.Expander]) '参考にする文章'
    Assert ($refs.Header -match '参考なし') 'Initial partner reference summary'
    $refs.IsExpanded = $true
    $panel.UpdateLayout()
    $choose = Find-Control $panel ([Windows.Controls.Button]) '従業員のセリフ'
    $slot = $choose.DataContext
    Assert ($vm.PartnerEditor.Source -eq $model -and $slot -eq $model.References[2]) 'Choose partner reference, not employee reference'
    Assert ($model.SelectReference($slot,$model.ReferenceOptions($slot)[0]) -and $slot.Selected.Text -eq 'employee') 'Choose employee adoption'
    Assert ($refs.Header -match '従業員のセリフ' -and $vm.InteractionText.ReferenceSummary -match '参考なし') 'Independent panels'
    $slot.Clear.Execute($null)
    Assert ($refs.Header -match '参考なし') 'Clear partner reference'
    $refs.IsExpanded = $false
    $vm.InteractionText.TextModels.Add('shared-model')
    $models = Find-Control $panel ([Windows.Controls.ComboBox]) '生成モデル'
    $models.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,0)
    Assert ($vm.InteractionText.TextModel -eq 'shared-model') 'Shared model selection'
    $generate = Find-Control $panel ([Windows.Controls.Button]) 'このセルの空欄を生成'
    Assert ($generate.Command -eq $model.Generate -and $generate.Command.CanExecute($null)) 'Generate binding'
    (Find-Control $panel ([Windows.Controls.Expander]) '一括生成・再生成').IsExpanded=$true
    $panel.UpdateLayout()
    $previewButton = Find-Control $panel ([Windows.Controls.Button]) '参考文と対象を事前確認'
    Assert ($previewButton.DataContext.BatchKind -eq 'Partner') 'Reference batch entry'
    $batch = Find-Control $panel ([Windows.Controls.Button]) '空欄を一括生成・再開'
    $stop = Find-Control $panel ([Windows.Controls.Button]) '生成を中断'
    Assert ($batch.Command -eq $model.GenerateBatch -and $stop.Command -eq $model.StopGeneration) 'Batch controls'
    $box = $window.FindName('PartnerBox')
    Assert ($box.Items.Count -eq 3 -and $box.SelectedItem -eq $vm.Characters[2]) 'Role filter'
    $guide = Find-Control $panel ([Windows.Controls.TextBox]) '追加プロンプト'
    $guide.Text = 'guide-A'
    Assert ($model.Current.TextInstruction -eq 'guide-A') 'Instruction binding'
    $inputBox = Find-Control $panel ([Windows.Controls.TextBox]) '生成候補の本文'
    $inputBox.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'A1')
    $editor=$vm.PartnerEditor
    Assert ((Find-Control $panel ([Windows.Controls.Button]) 'このセルを再生成').Command -eq $model.RegenerateCell) 'Regenerate target'
    $button = Find-Control $panel ([Windows.Controls.Button]) 'パターンに追加'
    $button.Command.Execute($button.CommandParameter)
    Assert (!$editor.Adopted.Count -and $editor.Choices[0].Pattern.Text -eq 'A1') 'Copy before adoption'
    $editor.Choices[0].Selected=$true
    $adopt = Find-Control $panel ([Windows.Controls.Button]) '選択した文章を採用'
    Assert ($adopt.Command.CanExecute($null)) 'Button binding'
    $adopt.Command.Execute($null)
    Assert ($model.Current.Adopted[0] -eq 'A1') 'Single adoption'
    $employees = Find-Control $panel ([Windows.Controls.ComboBox]) 'コピー元の従業員'
    Assert ($employees.Items.Count -eq 2 -and $model.LegacyLines.Count -eq 10) 'Source selector and all legacy fields'
    $copy = Find-Control $panel ([Windows.Controls.Button]) '候補にコピー'
    Assert ($copy.Command.CanExecute($copy.CommandParameter)) 'Copy command'
    $copy.Command.Execute($copy.CommandParameter)
    Assert ($model.Current.Drafts[1].Text -eq 'original') 'Copy to first blank'
    $copy.Command.Execute($copy.CommandParameter)
    Assert (!$model.Current.Drafts[2].Text) 'No duplicate draft'
    $model.Current.Drafts[0].Text = 'edited A1'
    $model.CopyLegacyLine.Execute($model.LegacyLines[4])
    Assert (!$model.Current.Drafts[2].Text -and $model.Current.Adopted[0] -eq 'A1') 'No duplicate adoption'
    $model.CopyLegacyLine.Execute($model.LegacyLines[2])
    $model.CopyLegacyLine.Execute($model.LegacyLines[6])
    Assert (($model.Current.Drafts.Text -join ',') -eq 'edited A1,original,draft customer') 'No overwrite when full'
    $employees.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,1)
    Assert ($model.LegacyLines.Count -eq 0 -and $vm.SelectedCharacter -eq $vm.Characters[0]) 'Independent source'
    $employees.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,0)
    $box.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,1)
    Assert ($model.SelectedPartner -eq $vm.Characters[3] -and !$model.Current.Drafts[0].Text) 'Switch customer'
    Assert ($vm.PartnerEditor -ne $editor -and !$editor.Adopt.CanExecute($null) -and !$editor.Release.CanExecute($null)) 'No stale adoption'
    Assert (!$vm.PartnerEditor.Instruction -and !$vm.PartnerEditor.Choices[0].Selected) 'Independent settings'
    $model.Current.Drafts[0].Text = 'B1'
    $vm.PartnerEditor.CopyAll.Execute($null)
    $vm.PartnerEditor.Choices[0].Selected=$true
    $vm.PartnerEditor.Adopt.Execute($null)
    Assert ($vm.InteractionText.Current.CustomerDialogue -eq 'original') 'Employee isolation'
} finally { $window.Close() }
$model.SelectedPartner = $model.Partners[2]
$model.CopyLegacyLine.Execute($model.LegacyLines[9])
Assert ($model.Current.Drafts[0].Text -eq 'player3' -and !$model.Current.Adopted.Count) 'Additional adopted player line to draft'
Assert ($source.Adoption.AdditionalText[1].PlayerDialogue -eq 'player3' -and $source.TextDrafts[0].CustomerDialogue -eq 'draft customer') 'Source intact'
for ($i=0; $i -lt 3; $i++) { $model.Current.Drafts[$i].Text = "P$i" }
$playerEditor=$vm.PartnerEditor
$playerEditor.CopyAll.Execute($null)
foreach ($choice in $playerEditor.Choices) { $choice.Selected=$true }
$playerEditor.Adopt.Execute($null)
Assert (($playerEditor.Adopted -join ',') -eq 'P0,P1,P2') 'Adopt player patterns in order'
$model.Current.Drafts[1].Text = ' P0 '
$model.AdoptThree.Execute($null)
Assert (($model.Current.Adopted -join ',') -eq 'P0,P1,P2') 'Duplicate rejection and adoption snapshot'
$model.Current.Drafts[1].Text = 'edited'
$vm.SelectedCharacter = $vm.Characters[1]
Assert ($model.Current.Drafts[1].Text -eq 'edited') 'Reusable across employees'
foreach ($index in 1,6) {
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$index]
    Assert (!$model.Current.Drafts[0].Text) 'Separate action or reaction'
    Assert (!$vm.PartnerEditor.Adopted.Count -and !$playerEditor.Release.CanExecute($null)) 'Independent cell adoption'
    $model.Current.Drafts[0].Text = "Cell$index"
}
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[1]
Assert (!$model.Current.Drafts[0].Text) 'Separate interaction'
$model.Current.Drafts[0].Text = 'Coffee'
Assert ($model.TrySave()) 'Save'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.PartnerDialogue
Assert ($model.Current.Adopted[0] -eq 'A1' -and $model.Current.Drafts[2].Text -eq 'draft customer') 'Reload customer A'
$model.SelectedPartner = $model.Partners[1]
Assert ($model.Current.Adopted[0] -eq 'B1') 'Reload customer B'
Assert ($vm.PartnerEditor.Choices[0].Pattern.Text -eq 'B1' -and !$vm.PartnerEditor.Choices[0].Selected) 'Reload patterns without checks'
$model.SelectedPartner = $model.Partners[2]
Assert ($model.Current.Drafts[1].Text -eq 'edited' -and $model.Current.Adopted[1] -eq 'P1') 'Reload player'
$model.ClearAdoption.Execute($null)
foreach ($index in 1,6) {
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$index]
    Assert ($model.Current.Drafts[0].Text -eq "Cell$index") 'Reload cell'
}
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[7]
Assert (!$model.Current.TextInstruction) 'Separate cell'
$model.Current.TextInstruction = 'guide-only'
Assert ($model.TrySave()) 'Save clear'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.PartnerDialogue
$model.SelectedPartner = $model.Partners[2]
Assert ($model.Current.Adopted.Count -eq 0 -and $model.Current.Drafts[1].Text -eq 'edited') 'Clear keeps drafts'
Assert (!$model.Current.TextInstruction) 'Separate player'
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[7]
Assert ($model.Current.TextInstruction -eq 'guide-only') 'Reload instruction without drafts'
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[1]
Assert ($model.Current.Drafts[0].Text -eq 'Coffee') 'Reload interaction'
$file = Join-Path $dir 'partner-dialogues.json'
[IO.File]::WriteAllText($file,'[null]')
$model = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path).PartnerDialogue
Assert (!$model.TrySave() -and [IO.File]::ReadAllText($file) -eq '[null]') 'Invalid input protected'
'Partner dialogue checks passed'

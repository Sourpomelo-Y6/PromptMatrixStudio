$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Narration-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($model.Message)" } }
function Find-Control($root, $type, $value) {
    if ($root -is $type -and ($root.Header -eq $value -or $root.Content -eq $value -or [Windows.Automation.AutomationProperties]::GetName($root) -eq $value)) { return $root }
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
$vm.InteractionText.Current.CustomerDialogue = 'original'
$model.Current.PreDialogueNarration = 'legacy before'
$model.Current.Narration = 'legacy after'
$model.Current.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{PreDialogueNarration=" before "; Narration="draft after"})
$model.Current.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{PreDialogueNarration="draft before"; Narration=" "})
$model.Current.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
    CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='old line'; Narration='old adoption'; PreDialogueNarration='old before'
    AdditionalText=@(
        [PromptMatrixStudio.Models.SceneTextDraft]@{CustomerDialogue='c2'; PlayerDialogue='p2'; EmployeeDialogue='e2'; Narration='after two'; PreDialogueNarration='before two'}
        [PromptMatrixStudio.Models.SceneTextDraft]@{CustomerDialogue='c3'; PlayerDialogue='p3'; EmployeeDialogue='e3'; Narration='after three'; PreDialogueNarration='before three'}
    )
}
Assert ($model.TrySave()) 'Initial save'
$file = Join-Path $dir 'cell-texts.json'
$rows = Get-Content $file -Raw | ConvertFrom-Json
foreach ($row in $rows) {
    $row.PSObject.Properties.Remove('BeforeSpeech')
    $row.PSObject.Properties.Remove('AfterSpeech')
}
[IO.File]::WriteAllText($file,(ConvertTo-Json -InputObject @($rows) -Depth 20))
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.InteractionText
Assert ($model.NarrationEditors.Count -eq 2 -and !$model.NarrationEditors[0].Drafts[0].Text) 'Load legacy data'
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
try {
    $panel = $window.Content
    $tabs = $panel.Children | Where-Object { $_ -is [Windows.Controls.TabControl] }
    $tabs.SelectedItem = $tabs.Items | Where-Object Header -eq '発言前の描写'
    $panel.Measure([Windows.Size]::new(1450,1100))
    $panel.Arrange([Windows.Rect]::new(0,0,1450,1100))
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $model.TextModels.Add('mock')
    foreach ($editor in $model.NarrationEditors) {
        $tabs.SelectedItem = $tabs.Items | Where-Object Header -eq $editor.Title
        $panel.UpdateLayout()
        $inputField = Find-Control $panel ([Windows.Controls.TextBox]) '追加プロンプト'
        Assert ($inputField.DataContext.Source -eq $editor) 'Correct editor side'
        $inputField.Text = $editor.Title
        Assert ($editor.TextInstruction -eq $editor.Title) 'Instruction binding'
    }
    $window.FindName('BeforeTab').IsSelected=$true
    $panel.UpdateLayout()
    Assert ($vm.BeforeEditor.Instruction -eq '発言前の描写' -and $vm.AfterEditor.Instruction -eq '発言後の描写') 'Independent prompts'
    (Find-Control $panel ([Windows.Controls.Expander]) '一括生成・再生成').IsExpanded=$true
    $panel.UpdateLayout()
    $models = Find-Control $panel ([Windows.Controls.ComboBox]) '生成モデル'
    $models.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,0)
    Assert ($model.TextModel -eq 'mock') 'Shared model binding'
    $mode = Find-Control $panel ([Windows.Controls.ComboBox]) '語りの一括生成対象'
    $previewButton = Find-Control $panel ([Windows.Controls.Button]) '参考文と対象を事前確認'
    Assert ($previewButton.DataContext.BatchKind -eq 'Narration') 'Reference batch entry'
    $batch = Find-Control $panel ([Windows.Controls.Button]) '空欄を一括生成・再開'
    Assert ($mode.SelectedValue -eq 'both' -and $batch.Command -eq $model.GenerateNarrationBatch -and $model.NarrationScope -match '残り 288 案') 'Batch controls'
    $mode.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,0)
    Assert ($model.NarrationMode -eq 'before' -and $model.NarrationScope -match '残り 144 案') 'Before scope'
    $generate = Find-Control $panel ([Windows.Controls.Button]) 'このセルの空欄を生成'
    Assert ($generate.Command -eq $model.GenerateNarration -and $generate.CommandParameter -eq $model.NarrationEditors[0]) 'Generation binding'
    $before,$after = $model.NarrationEditors
    $inputBox = Find-Control $panel ([Windows.Controls.TextBox]) '生成候補の本文'
    $button = Find-Control $panel ([Windows.Controls.Button]) '選択した文章を採用'
    Assert (!$button.Command.CanExecute($button.CommandParameter)) 'No empty adoption'
    $inputBox.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'before')
    $copyDraft=Find-Control $panel ([Windows.Controls.Button]) 'パターンに追加'
    $copyDraft.Command.Execute($copyDraft.CommandParameter)
    $vm.BeforeEditor.Choices[0].Selected=$true
    Assert ($button.Command.CanExecute($button.CommandParameter)) 'WPF input'
    $button.Command.Execute($button.CommandParameter)
    $inputBox.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'edited')
    Assert ($before.Adopted[0] -eq 'before' -and !$after.Adopted.Count) 'Independent snapshot'
    $refPanel = Find-Control $panel ([Windows.Controls.Expander]) '参考にする文章'
    Assert ($refPanel.DataContext.Source -eq $before -and $refPanel.Header -match '参考なし') 'Before speech reference panel'
    $refPanel.IsExpanded = $true
    $panel.UpdateLayout()
    $chooseBefore = Find-Control $refPanel ([Windows.Controls.Button]) '発言前の描写の文体'
    $refSlot = $chooseBefore.DataContext
    Assert ($refPanel.DataContext.Source -eq $before -and $refSlot -eq $before.References[0]) 'Picker targets narration editor'
    $options = $before.ReferenceOptions($refSlot)
    Assert ($options[0].Source -match '採用済み' -and @($options | Where-Object {$_.Source -match '候補' -and $_.Text -eq 'edited'}).Count -eq 1 -and $options.Source -match 'パターン') 'Independent narration sources'
    Assert ($before.SelectReference($refSlot,$options[0]) -and $refPanel.Header -match '1件選択中' -and $after.ReferenceSummary -match '参考なし') 'Select on left only'
    Assert (!$after.SelectReference($refSlot,$options[0])) 'Reject slot from another panel'
    $window.FindName('AfterTab').IsSelected=$true
    $panel.UpdateLayout()
    $afterRefs = Find-Control $panel ([Windows.Controls.Expander]) '参考にする文章'
    Assert ($afterRefs.DataContext.Source -eq $after -and $afterRefs.Header -match '参考なし') 'No shared references'
    (Find-Control $panel ([Windows.Controls.Expander]) '一括生成・再生成').IsExpanded=$true
    $panel.UpdateLayout()
    $afterMode=Find-Control $panel ([Windows.Controls.ComboBox]) '語りの一括生成対象'
    Assert ($afterMode.SelectedValue -eq 'before') 'Keep explicit batch selection across tabs'
    $afterMode.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,1)
    Assert ($model.NarrationMode -eq 'after' -and $model.NarrationScope -match '残り 144 案') 'After only'
    $afterMode.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,2)
    Assert ($model.NarrationMode -eq 'both' -and $model.NarrationScope -match '残り 287 案') 'Both from after tab'
    $window.FindName('BeforeTab').IsSelected=$true
    $panel.UpdateLayout()
    $refPanel=Find-Control $panel ([Windows.Controls.Expander]) '参考にする文章'
    Assert ($refPanel.Header -match '1件選択中' -and $vm.BeforeEditor.Choices[0].Selected) 'Keep reference and checks across tabs'
    $refSlot.Clear.Execute($null)
    Assert ($refPanel.Header -match '参考なし') 'Clear narration reference'
    $refPanel.IsExpanded = $false
    Assert ($before.LegacyLines.Count -eq 6 -and $after.LegacyLines.Count -eq 5) 'All legacy sources except blanks'
    $panelCopy = Find-Control $panel ([Windows.Controls.Expander]) '語りのコピー元'
    $panelCopy.IsExpanded = $true
    $panel.UpdateLayout()
    $copy = Find-Control $panel ([Windows.Controls.Button]) '候補にコピー'
    Assert ($copy.Command.CanExecute($copy.CommandParameter)) 'Copy binding'
    $copy.Command.Execute($copy.CommandParameter)
    Assert ($before.Drafts[1].Text -eq 'legacy before' -and !$after.Drafts[1].Text) 'Copy to first blank on correct side'
    $copy.Command.Execute($copy.CommandParameter)
    $before.CopyLegacy.Execute($before.LegacyLines[1])
    Assert (!$before.Drafts[2].Text -and $before.Adopted[0] -eq 'before') 'Reject duplicate candidate and trimmed adoption'
    $before.CopyLegacy.Execute($before.LegacyLines[2])
    $before.CopyLegacy.Execute($before.LegacyLines[3])
    Assert (($before.Drafts.Text -join ',') -eq 'edited,legacy before,draft before') 'Preserve full slots'
    $after.CopyLegacy.Execute($before.LegacyLines[0])
    Assert (!$after.Drafts[0].Text) 'Wrong side blocked'
    $tabs.SelectedItem = $tabs.Items | Where-Object Header -eq '従業員のセリフ'
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    Assert ($tabs.SelectedItem -eq $window.FindName('EmployeeTab')) 'Employee tab title'
    $references = Find-Control $panel ([Windows.Controls.Expander]) '参考にする文章'
    Assert (!$references.IsExpanded -and $references.Header -match '参考なし') 'No reference by default'
    $references.IsExpanded = $true
    $panel.UpdateLayout()
    $choose = Find-Control $panel ([Windows.Controls.Button]) '発言前の描写'
    $slot = $model.References[3]
    Assert ($choose.DataContext -eq $slot -and $model.SelectReference($slot,$model.ReferenceOptions($slot)[0])) 'Choose before text in reference panel'
    Assert ($references.Header -match '発言前の描写' -and $slot.Selected.Text -eq 'before') 'Selected source and summary'
    $slot.Clear.Execute($null)
    Assert ($references.Header -match '参考なし') 'Clear reference'
    $references.IsExpanded = $false
    $cards = Find-Control $panel ([Windows.Controls.ItemsControl]) '生成候補3枠'
    Assert ($cards.Items.Count -eq 3 -and $model.Current.TextDrafts.Count -eq 2) 'Show three slots without creating blank records'
    Assert (($model.DraftSlots.Title -join ',') -eq '第1案,第2案,第3案' -and $model.DraftSummary -match '0/3案・残り3案') 'Number three empty slots'
    $third = $cards.ItemContainerGenerator.ContainerFromIndex(2)
    foreach ($i in 0,2) {
        $card = $cards.ItemContainerGenerator.ContainerFromIndex($i)
        $tagsPanel = Find-Control $card ([Windows.Controls.Expander]) '画像用の単語タグ（任意）'
        $tagsPanel.IsExpanded = $true
    }
    $panel.UpdateLayout()
    $thirdBox = Find-Control $third ([Windows.Controls.TextBox]) '生成候補の本文'
    $thirdBox.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'manual third')
    $thirdTags = Find-Control $third ([Windows.Controls.TextBox]) '文章候補の画像プロンプト'
    $thirdTags.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'third tag')
    $summary = Find-Control $panel ([Windows.Controls.TextBlock]) '選択セルの候補数'
    Assert ($thirdBox.Text -eq 'manual third' -and $summary.Text -match '1/3案・残り2案' -and $model.DraftSlots[2].Status -eq '入力済み') 'Type in missing third slot'
    $candidate = Find-Control $panel ([Windows.Controls.TextBox]) '生成候補の本文'
    $candidate.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'new employee line')
    Assert ($summary.Text -match '2/3案・残り1案' -and $model.DraftSlots[1].Status -eq '未生成' -and $model.BatchScope -match '不足 142 案') 'One missing line'
    $second = Find-Control ($cards.ItemContainerGenerator.ContainerFromIndex(1)) ([Windows.Controls.TextBox]) '生成候補の本文'
    $second.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'second')
    Assert ($summary.Text -match '3/3案・残り0案' -and !$model.GenerateDrafts.CanExecute($null)) 'All slots filled'
    $second.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'  ')
    Assert ($summary.Text -match '2/3案・残り1案' -and $model.GenerateDrafts.CanExecute($null)) 'Whitespace counts as blank'
    $tags = Find-Control $panel ([Windows.Controls.TextBox]) '文章候補の画像プロンプト'
    $tags.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'smile')
    $apply = Find-Control $panel ([Windows.Controls.Button]) 'パターンに追加'
    $apply.Command.Execute($apply.CommandParameter)
    $queue = Find-Control $panel ([Windows.Controls.Button]) '画像生成にこの案を使う'
    $queue.Command.Execute($queue.CommandParameter)
    Assert ($model.Current.Dialogues[0].Text -eq 'new employee line' -and $model.Current.Narration -eq 'legacy after') 'Apply only employee dialogue'
    $model.ClearDrafts.Execute($null)
    Assert ($summary.Text -match '0/3案・残り3案' -and !$thirdBox.Text -and $thirdTags.Text -eq 'third tag') 'Clear refreshes UI and retains tag'
    $slot = $model.Current.TextDrafts[0]
    Assert (!$slot.EmployeeDialogue -and $slot.Narration -eq 'draft after' -and $slot.ImagePrompt -eq 'smile' -and $model.Current.QueuedImageDraftId -eq $slot.Id) 'Clear only employee text'
    Assert ($model.Current.Adoption.Narration -eq 'old adoption' -and $model.Current.Adoption.AdditionalText[1].Narration -eq 'after three') 'Keep adoption'
    $saveEmployee = Find-Control $panel ([Windows.Controls.Button]) '保存'
    Assert ($saveEmployee.IsEnabled -and $saveEmployee.Command -eq $model.SaveTexts) 'Employee save button'
    $saveEmployee.Command.Execute($null)
    $savedCell = ([PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)).InteractionText.Current
    Assert ($savedCell.TextDrafts[0].Narration -eq 'draft after' -and $savedCell.Dialogues[0].Text -eq 'new employee line' -and $savedCell.AfterSpeech.Drafts[0].Text -eq $after.Drafts[0].Text) 'Reload after employee edit and clear'
    $model.Current.Narration = 'changed after'
    $tabs.SelectedItem = $tabs.Items | Where-Object Header -eq '発言後の描写'
    Assert ($after.LegacyLines[0].Text -eq 'changed after') 'Refresh on tab return'
    $model.Current.Narration = 'legacy after'
    $after.CopyLegacy.Execute($after.LegacyLines[0])
    Assert (!$after.Drafts[0].Text -and $after.LegacyLines[0].Text -eq 'legacy after') 'Reject stale source'
    $after.CopyLegacy.Execute($after.LegacyLines[4])
    Assert ($after.Drafts[0].Text -eq 'after three' -and !$after.Adopted.Count) 'Copy third adopted description without adopting it'
    foreach ($i in 0..2) { $after.Drafts[$i].Text = "after$i" }
    $panel.UpdateLayout()
    $afterModel = $vm.AfterEditor
    Assert ((Find-Control $panel ([Windows.Controls.Button]) 'このセルを再生成').Command -eq $after.RegenerateCell) 'After regeneration command'
    $afterModel.CopyAll.Execute($null)
    foreach ($choice in $afterModel.Choices) { $choice.Selected=$true }
    $afterModel.Adopt.Execute($null)
    $after.Drafts[2].Text = ' after1 '
    $after.AdoptThree.Execute($null)
    Assert (($after.Adopted -join ',') -eq 'after0,after1,after2') 'Duplicate does not replace adoption'
    $after.Drafts[2].Text = 'rewritten'
    $after.Drafts[2].Text = ""
    $after.CopyLegacy.Execute($after.LegacyLines[2])
    Assert ($after.Drafts[2].Text -eq "old adoption" -and $after.Adopted[2] -eq "after2") "Keep adopted description"
    $after.Drafts[2].Text = "rewritten"
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $employee = Find-Control $panel ([Windows.Controls.ComboBox]) '語りの従業員'
    $employee.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,1)
    Assert ($vm.SelectedCharacter -eq $vm.Characters[1] -and !$model.NarrationEditors[0].Drafts[0].Text) 'Employee isolation'
    Assert (!$afterModel.Release.CanExecute($null) -and !$afterModel.Regenerate.CanExecute($null)) 'Old editor blocked'
    Assert (!$model.NarrationEditors[0].LegacyLines.Count) "Source follows employee"
    $model.NarrationEditors[0].Drafts[0].Text = "other employee"
    $employee.SetCurrentValue([Windows.Controls.Primitives.Selector]::SelectedIndexProperty,0)
    $panel.UpdateLayout()
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $save = Find-Control $panel ([Windows.Controls.Button]) '保存'
    Assert ($save.Command -eq $model.SaveTexts) 'Save binding after employee switch'
    $save.Command.Execute($null)
    $tabs.SelectedItem = $window.FindName('EmployeeTab')
    foreach ($role in 'customer','player') {
        $vm.SelectedCharacter.StudioRole = $role
        $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
        Assert ($model.CanEdit -and !$model.EmployeeCell -and !$model.CanEditEmployee -and !$model.BatchScope) "Keep shared cell only for $role"
        Assert (!$model.GenerateDrafts.CanExecute($null) -and !$model.GenerateBatch.CanExecute($null) -and !$model.AddDialogue.CanExecute($null) -and !$model.UseDraft.CanExecute($slot)) "Block $role commands"
        Assert (!$window.FindName('EmployeeEditorHost').IsEnabled) "Disable employee panel for $role"
    }
    $vm.SelectedCharacter.StudioRole = 'employee'
    Assert ($model.CanEditEmployee -and $model.GenerateDrafts.CanExecute($null) -and $model.EmployeeCell.TextDrafts[0].Id -eq $slot.Id) 'Restore employee editor'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    Assert ($model.DraftSlots.Count -eq 3 -and !$model.Current.TextDrafts.Count) 'Empty cell stays empty on display'
    $model.DraftSlots[2].ImagePrompt = 'tag-first'
    $model.DraftSlots[2].EmployeeDialogue = 'start at three'
    Assert (!$model.Current.TextDrafts[0].EmployeeDialogue -and $model.Current.TextDrafts[2].ImagePrompt -eq 'tag-first') 'Tag first in third position'
    Assert ($model.TrySave()) 'Save sparse entries'
    $loaded = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $loaded.Matrix.SelectedCell = $loaded.Matrix.Cells[1]
    Assert ($loaded.InteractionText.DraftSlots[2].EmployeeDialogue -eq 'start at three' -and $loaded.InteractionText.DraftSlots[2].ImagePrompt -eq 'tag-first' -and $loaded.InteractionText.DraftSummary -match '1/3案') 'Reload sparse entries'
} finally { $window.Close() }
foreach ($i in 1,6) {
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$i]
    Assert (!$model.NarrationEditors[0].Drafts[0].Text) 'Cell isolation'
    $model.NarrationEditors[0].Drafts[0].Text = "cell$i"
}
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[1]
Assert (!$model.NarrationEditors[0].Drafts[0].Text) 'Interaction isolation'
$model.NarrationEditors[0].Drafts[0].Text = 'other interaction'
Assert ($model.TrySave()) 'Save all'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.InteractionText
$before,$after = $model.NarrationEditors
Assert ($before.Drafts[1].Text -eq "legacy before" -and $before.Drafts[2].Text -eq "draft before" -and $model.Current.TextDrafts[1].PreDialogueNarration -eq "draft before" -and $model.Current.Adoption.AdditionalText[1].Narration -eq "after three") "Reload copies and sources"
Assert ($before.Drafts[0].Text -eq 'edited' -and $before.Adopted[0] -eq 'before') 'Reload before'
Assert ($after.Drafts[2].Text -eq 'rewritten' -and $after.Adopted[2] -eq 'after2') 'Reload after'
Assert ($model.Current.PreDialogueNarration -eq 'legacy before' -and $model.Current.Narration -eq 'legacy after' -and $model.Current.Adoption.Narration -eq 'old adoption') 'Legacy unchanged'
Assert ($vm.BeforeEditor.Instruction -eq '発言前の描写' -and $vm.AfterEditor.Instruction -eq '発言後の描写') 'Reload distinct instructions'
Assert ($vm.BeforeEditor.Choices[0].Pattern.Text -eq 'before' -and $vm.AfterEditor.Choices.Count -eq 3) 'Reload distinct patterns'
$vm.BeforeEditor.Release.Execute($null)
Assert ($model.TrySave()) 'Save clear'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.InteractionText
$before,$after = $model.NarrationEditors
Assert (!$before.Adopted.Count -and $before.Drafts[0].Text -eq 'edited' -and $after.Adopted.Count -eq 3) 'Independent clear'
$vm.SelectedCharacter = $vm.Characters[2]
Assert (!$model.NarrationEditors.Count) 'No partner narration'
$vm.SelectedCharacter = $vm.Characters[1]
Assert ($model.NarrationEditors[0].Drafts[0].Text -eq 'other employee') 'Reload other employee'
$vm.SelectedCharacter = $vm.Characters[0]
foreach ($i in 1,6) {
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$i]
    Assert ($model.NarrationEditors[0].Drafts[0].Text -eq "cell$i") 'Reload other cell'
}
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[1]
Assert ($model.NarrationEditors[0].Drafts[0].Text -eq 'other interaction') 'Reload other interaction'
$rows = Get-Content $file -Raw | ConvertFrom-Json
$rows[0].BeforeSpeech.Adopted = @('invalid','invalid')
$invalid = ConvertTo-Json -InputObject @($rows) -Depth 20
[IO.File]::WriteAllText($file,$invalid)
$model = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path).InteractionText
Assert (!$model.TrySave() -and [IO.File]::ReadAllText($file) -eq $invalid) 'Reject malformed adoption without overwriting'
'Narration checks passed'

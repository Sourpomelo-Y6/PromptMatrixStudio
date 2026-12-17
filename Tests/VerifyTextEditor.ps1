$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Editor-' + [guid]::NewGuid().ToString('N'))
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
foreach ($role in 'employee','customer','player') {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = $role
    $vm.SelectedCharacter.StudioRole = $role
}
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name = 'scene'
$vm.SelectedCharacter = $vm.Characters[0]
$text = $vm.InteractionText
$text.TextModels.Add('mock')
$text.TextModel = 'mock'
$panel = [PromptMatrixStudio.Views.TextEditor]::new()
function Layout {
    $panel.Measure([Windows.Size]::new(1150,830))
    $panel.Arrange([Windows.Rect]::new(0,0,1150,830))
    $panel.UpdateLayout()
    [Windows.Input.CommandManager]::InvalidateRequerySuggested()
    $panel.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Button($name) {
    $btn = Find-Control $panel ([Windows.Controls.Button]) $name
    Assert ($null -ne $btn) "Missing $name"
    return $btn
}
function Invoke-Button($name) {
    $btn = Button $name
    Assert ($btn.IsEnabled -and $btn.Command.CanExecute($btn.CommandParameter)) "Disabled $name"
    $btn.Command.Execute($btn.CommandParameter)
    Layout
}
foreach ($source in $text,$vm.PartnerDialogue,$text.NarrationEditors[0],$text.NarrationEditors[1]) {
    $model = [PromptMatrixStudio.ViewModels.TextEditorModel]::new($vm,$source,$null,$null)
    $panel.DataContext = $model
    Layout
    $batchPanel = Find-Control $panel ([Windows.Controls.Expander]) '一括生成・再生成'
    $batchPanel.IsExpanded = $true
    Layout
    $instruction = Find-Control $panel ([Windows.Controls.TextBox]) '追加プロンプト'
    $instruction.Text = '初めて来店した客らしく、丁寧な口調で。'
    Assert ($model.Instruction -eq $instruction.Text) 'Instruction binding'
    Assert ((Button 'このセルの空欄を生成').Command -eq $model.Generate) 'Generate command'
    Assert ((Button '空欄を一括生成・再開').Command -eq $model.Batch) 'Batch command'
    Assert (!$model.Adopt.CanExecute($null) -and $model.Reason) 'Zero'
    Assert (!(Button 'このセルを再生成').IsEnabled) 'No command, no destructive action'
    Assert ((Button 'このセルの空欄を生成').CommandParameter -eq $model.GenerateParameter) 'Correct narration side'
    $draft = Find-Control $panel ([Windows.Controls.TextBox]) '生成候補の本文'
    $draft.Text = 'おすすめを教えていただけますか？'
    $model.Drafts[1].Text = ' こちらは初めてなんです。 '
    $model.Drafts[2].Text = '窓際の席は空いていますか？'
    Layout
    Invoke-Button 'パターンに追加'
    Invoke-Button '3案すべてパターンに追加'
    Invoke-Button '3案すべてパターンに追加'
    Assert ($model.Choices.Count -eq 3 -and ($model.Choices.Pattern.Text -join ',') -eq 'おすすめを教えていただけますか？,こちらは初めてなんです。,窓際の席は空いていますか？') 'Order and duplicate filtering'
    Assert ($model.Drafts[1].Text -eq ' こちらは初めてなんです。 ') 'Preserve originals'
    if ($source -eq $text) {
        $text.DraftSlots[0].ImagePrompt = 'keep'
        $text.QueueImageDraft.Execute($text.DraftSlots[0].Draft)
    }
    Invoke-Button '消去'
    Assert (!$model.Drafts[0].Text -and $model.Choices[0].Pattern.Text -eq 'おすすめを教えていただけますか？') 'Clear only draft'
    $check = Find-Control $panel ([Windows.Controls.CheckBox]) 'パターン3を選択'
    $check.IsChecked = $true
    Layout
    Assert ($model.Choices[2].Selected) 'Checkbox binding'
    if ($source -eq $text) {
        Assert (!$model.Adopt.CanExecute($null) -and $text.DraftSlots[0].ImagePrompt -eq 'keep' -and $text.Current.QueuedImageDraftId) 'Gallery guard and image metadata'
        continue
    }
    Invoke-Button '選択した文章を採用'
    Assert ($model.Adopted[0] -eq '窓際の席は空いていますか？') 'Single adoption'
    $model.Choices[0].Selected = $true
    Assert (!$model.Adopt.CanExecute($null) -and $model.Reason) 'Two'
    $model.Choices[1].Selected = $true
    Layout
    Invoke-Button '選択した文章を採用'
    Assert (($model.Adopted -join ',') -eq 'おすすめを教えていただけますか？,こちらは初めてなんです。,窓際の席は空いていますか？') 'List order'
    if ($source -eq $vm.PartnerDialogue) {
        $model.Drafts[0].Text = '人気のメニューはどれですか？'
        Layout
        $bmp = [Windows.Media.Imaging.RenderTargetBitmap]::new(1150,830,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $bmp.Render($panel)
        $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
        $stream = [IO.File]::Create((Join-Path $dir 'TextEditor.png'))
        try { $png.Save($stream) } finally { $stream.Dispose() }
    }
    $edit = Find-Control $panel ([Windows.Controls.TextBox]) 'パターン1'
    $edit.Text = '  '
    Assert (!$model.Adopt.CanExecute($null) -and $model.Reason -match '空欄') 'Blank'
    $edit.Text = ' 窓際の席は空いていますか？ '
    Assert (!$model.Adopt.CanExecute($null) -and $model.Reason -match '同じ') 'Duplicate'
    $edit.Text = 'edited'
    Invoke-Button 'パターンを追加'
    $model.Choices[3].Pattern.Text = 'four'
    $model.Choices[3].Selected = $true
    Assert (!$model.Adopt.CanExecute($null)) 'Four'
    Invoke-Button '削除'
    Assert ($model.Adopted[0] -eq 'おすすめを教えていただけますか？' -and $model.Adopt.CanExecute($null)) 'Snapshot and selection retained'
    Invoke-Button '採用を解除'
    Assert (!$model.Adopted.Length -and $model.Choices.Count -eq 3) 'Release only'
    Invoke-Button '保存'
    Assert ($model.Message -match '保存しました') 'Save feedback'
}
'Common text editor checks passed'

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Workflow-' + [guid]::NewGuid().ToString('N'))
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
foreach ($role in 'employee','customer') {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = $role
    $vm.SelectedCharacter.StudioRole = $role
}
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name = 'scene'
$vm.SelectedCharacter = $vm.Characters[0]
foreach ($action in $vm.InteractionList.SelectedInteraction.Actions) { $action.Enabled = $action.Id -eq 'start' }
$store = [PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $dir 'generated'))
$png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=')
# Complete the supporting cells, leaving the first for the four WPF tabs.
foreach ($cell in $vm.Matrix.Cells) {
    $vm.Matrix.SelectedCell = $cell
    $target = $vm.Matrix.CaptureGenerationTarget()
    $store.SaveImage($target,$png)
    $vm.ImageGallery.Refresh()
    $vm.ImageGallery.AdoptImage.Execute($null)
    if ($cell -eq $vm.Matrix.Cells[0]) { continue }
    $vm.EmployeeEditor.Drafts[0].Text = $cell.Label
    $vm.EmployeeEditor.CopyAll.Execute($null)
    $vm.EmployeeEditor.Choices[0].Selected = $true
    $vm.EmployeeEditor.Adopt.Execute($null)
}
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel = $window.Content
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
$names = 'Employee','Partner','Before','After'
try {
    foreach ($name in $names) {
        $window.FindName($name+'Tab').IsSelected = $true
        Layout
        $model = $vm.($name+'Editor')
        $guide = Find-Control $panel ([Windows.Controls.TextBox]) '追加プロンプト'
        Assert ($guide.DataContext -eq $model) "Editor $name"
        $guide.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,"PRIVATE-guide-$name")
        foreach ($i in 0..2) { $model.Drafts[$i].Text = "$name-$i" }
        Layout
        Invoke-Button '3案すべてパターンに追加'
        foreach ($i in 3,1,2) {
            $box = Find-Control $panel ([Windows.Controls.CheckBox]) "パターン${i}を選択"
            $box.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$true)
            Layout
            if ($i -eq 3) {
                Invoke-Button $model.AdoptLabel
                Assert ($model.Adopted[0] -eq "$name-2") "Single $name"
                Invoke-Button $model.ReleaseLabel
                Assert (!$model.Adopted.Length -and $model.Choices.Count -eq 3) "Release $name"
            }
            if ($i -eq 1) { Assert (!$model.Adopt.CanExecute($null)) "Reject two $name" }
        }
        Invoke-Button $model.AdoptLabel
        $model.Drafts[0].Text = "PRIVATE-draft-$name"
        $model.Choices[0].Pattern.Text = "PRIVATE-pattern-$name"
        Invoke-Button '保存'
    }
} finally { $window.Close() }

$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
foreach ($name in $names) {
    $model = $vm.($name+'Editor')
    Assert ($model.Instruction -eq "PRIVATE-guide-$name" -and $model.Drafts[0].Text -eq "PRIVATE-draft-$name") "Reload $name"
    Assert ($model.Choices[0].Pattern.Text -eq "PRIVATE-pattern-$name" -and !($model.Choices.Selected -contains $true)) "Patterns $name"
    Assert (($model.Adopted -join ',') -eq "$name-0,$name-1,$name-2") "Snapshot $name"
}
$preview = [PromptMatrixStudio.ViewModels.CombinationPreviewModel]::new($vm)
Assert ($preview.Image -and ($preview.Choices.Text -join ',') -eq 'Partner-0,Before-0,Employee-0,After-0') 'Preview'
$export = $vm.DataExport
$export.OutputDirectory = Join-Path $dir 'packages'
$export.UseIndependentText = $true
Assert ($export.TryPrepareInteraction($true)) "Export $($export.InteractionInspection)"
$data = [PromptMatrixStudio.Services.GamePackageStorage]::Load($export.LastExportDirectory)
Assert ($data.SchemaVersion -eq 4 -and $data.Scenes.Count -eq 6) 'Read v4'
foreach ($i in 0..2) {
    Assert ($data.Scenes[0].Variants[$i].Dialogue['ja'] -eq "Employee-$i" -and $data.PartnerDialogues[0].Lines[$i]['ja'] -eq "Partner-$i") "Dialogue $i"
    Assert ($data.Narrations[0].Lines[$i]['ja'] -eq "Before-$i" -and $data.Narrations[1].Lines[$i]['ja'] -eq "After-$i") "Narration $i"
}
Assert ((Get-Content (Join-Path $export.LastExportDirectory 'manifest.json') -Raw) -notmatch 'PRIVATE') 'Exclude editing data'
'Four-tab workflow checks passed'

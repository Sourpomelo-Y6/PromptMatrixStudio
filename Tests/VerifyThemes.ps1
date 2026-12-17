$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$dir=Join-Path $repo ('TestResults/Theme-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
# Load only the palettes and styles. Avoid App.StartupUri and the default data directory.
$app = [Windows.Application]::new()
foreach ($palette in 'Light','Controls') {
    $dictionary=[Windows.ResourceDictionary]::new()
    $dictionary.set_Source([uri]::new("/PromptMatrixStudio;component/Themes/$palette.xaml",[UriKind]::Relative))
    $app.Resources.MergedDictionaries.Add($dictionary)
}
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $dir 'characters.json'))
foreach ($role in 'employee','customer') {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = if ($role -eq 'employee') {'美咲'} else {'蓮'}
    $vm.SelectedCharacter.StudioRole=$role
}
$vm.SelectedCharacter=$vm.Characters[0]
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name='カフェ接客'
$vm.InteractionText.TextModels.Add('mock')
$vm.InteractionText.TextModel='mock'
$editor=$vm.EmployeeEditor
$editor.Instruction='初めてのお客様に丁寧にメニューを説明する。'
$editor.Drafts[0].Text='本日のおすすめは季節のブレンドです。'
$editor.Drafts[1].Text='お好みに合わせてお作りしますね。'
$editor.CopyAll.Execute($null)
$editor.Choices[0].Selected=$true
$editor.Choices[1].Selected=$true
$vm.Settings.SelectedTheme='Dark'
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
function Layout($w,$width=1350,$height=935) {
    $w.Content.Measure([Windows.Size]::new($width,$height))
    $w.Content.Arrange([Windows.Rect]::new(0,0,$width,$height))
    $w.Content.UpdateLayout()
    $w.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Capture($w,$name) {
    $panel=$w.Content
    $panel.UpdateLayout()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($panel.ActualWidth,$panel.ActualHeight,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($panel)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream=[IO.File]::Create((Join-Path $dir "$name.png"))
    try { $png.Save($stream) } finally { $stream.Dispose() }
}
function Assert($ok,$label) { if (!$ok) {throw $label} }
function Find-Control($root,$type,$name) {
    if ($root -is $type -and (!$name -or $root.Text -eq $name -or $root.Content -eq $name -or $root.Header -eq $name -or [Windows.Automation.AutomationProperties]::GetName($root) -eq $name)) {return $root}
    for ($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($root);$i++) {
        $found=Find-Control ([Windows.Media.VisualTreeHelper]::GetChild($root,$i)) $type $name
        if ($found) {return $found}
    }
}
function Check-Brush($element,$property,$key) {
    $actual=$element.$property
    $expected=$app.FindResource($key)
    Assert ($null -ne $actual -and $actual.Color -eq $expected.Color) "$element $property expected $key ($expected), got $actual"
}
$window.FindName('EmployeeTab').IsSelected=$true
Layout $window
$panel=$window.Content
$editorControl=Find-Control $panel ([PromptMatrixStudio.Views.TextEditor])
$inputBox=Find-Control $panel ([Windows.Controls.TextBox]) '追加プロンプト'
$adopted=Find-Control $panel ([Windows.Controls.GroupBox]) '採用済みの文章'
$save=Find-Control $panel ([Windows.Controls.Button]) '保存'
$warn=Find-Control $panel ([Windows.Controls.TextBlock]) '未採用'
foreach ($theme in 'Dark','Light','Dark') {
    $vm.Settings.SelectedTheme=$theme
    Layout $window
    Capture $window $theme
    $background=if ($theme -eq 'Dark') {'#FF20242B'} else {'#FFF5F6F8'}
    Assert ($panel.Background.Color.ToString() -eq $background) "Palette $theme"
    Check-Brush $panel Background WindowBrush
    Check-Brush $editorControl Background WindowBrush
    Check-Brush $inputBox Background ControlBrush
    Check-Brush $inputBox Foreground TextBrush
    Check-Brush $inputBox CaretBrush TextBrush
    Check-Brush $adopted Background AdoptedBrush
    Check-Brush $save Background PrimaryBrush
    Check-Brush $save Foreground PrimaryTextBrush
    Check-Brush $warn Foreground MutedBrush
    Check-Brush (Find-Control $panel ([Windows.Controls.TextBlock]) $editor.Reason) Foreground WarningBrush
    Check-Brush (Find-Control $panel ([Windows.Controls.Button]) '一覧を取得') Background ControlBrush
    $stop=Find-Control $panel ([Windows.Controls.Button]) '生成を中断'
    Check-Brush $stop Foreground DisabledTextBrush
    $checkbox=Find-Control $panel ([Windows.Controls.CheckBox]) 'パターン1を選択'
    Check-Brush ($checkbox.Template.FindName('Box',$checkbox)) Background PrimaryBrush
    Assert ($inputBox.Text -eq $editor.Instruction -and $checkbox.IsChecked) 'State changed on theme switch'
}
$tabs=$panel.Children | Where-Object { $_ -is [Windows.Controls.TabControl] }
foreach ($theme in 'Light','Dark') {
    $vm.Settings.SelectedTheme=$theme
    foreach ($tab in $tabs.Items) {
        $tabs.SelectedItem=$tab
        Layout $window
        $field=Find-Control $tab.Content ([Windows.Controls.TextBox])
        if ($field -and $field.IsEnabled) {
            Check-Brush $field Background ControlBrush
            Check-Brush $field Foreground TextBrush
        }
        if ($tab.Name -in 'PartnerTab','HistoryTab','BeforeTab','AfterTab') { Capture $window $tab.Name }
    }
}
$grid=$window.FindName('ResponseRows')
Check-Brush $grid Background WindowBrush
$plans=$vm.InteractionText.PreviewBatchReferences($false)
$review=[PromptMatrixStudio.Views.BatchReferenceWindow]::new([PromptMatrixStudio.ViewModels.BatchReferencePreview[]]$plans)
Layout $review 1040 760
Capture $review 'Batch'
Check-Brush $review Background WindowBrush
$rows=Find-Control $review.Content ([Windows.Controls.DataGrid]) '対象セル'
Check-Brush $rows RowBackground SurfaceBrush
Check-Brush (Find-Control $rows ([Windows.Controls.Primitives.DataGridColumnHeader]) '行動 × 反応') Background ControlBrush
$slot=$vm.InteractionText.References[0]
$picker=[PromptMatrixStudio.Views.ReferenceWindow]::new($slot,$vm.InteractionText.ReferenceOptions($slot))
$legacy=[PromptMatrixStudio.Views.LegacyNarrationWindow]::new($vm,[PromptMatrixStudio.Models.AdoptedScene]@{Dialogue='sample'})
foreach ($theme in 'Dark','Light') {
    $vm.Settings.SelectedTheme=$theme
    $saved=[PromptMatrixStudio.ViewModels.ThemeSettingsModel]::new((Join-Path $dir 'settings.json'))
    Assert ($saved.SelectedTheme -eq $theme) 'Saved theme'
    foreach ($dialog in $window,$review,$picker,$legacy) {
        Check-Brush $dialog Background WindowBrush
        Check-Brush $dialog Foreground TextBrush
    }
}
$legacy.Close()
$picker.Close()
$review.Close()
$window.Close()
"Theme checks passed ($($tabs.Items.Count) tabs): $dir"

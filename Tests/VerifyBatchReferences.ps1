$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/BatchReferences-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw $label } }
$path = Join-Path $dir 'references/characters.json'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
foreach ($role in 'employee','employee','customer','player') {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = "Person-$($vm.Characters.Count)"
    $vm.SelectedCharacter.StudioRole = $role
}
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name = 'scene'
$model = $vm.InteractionText
$vm.SelectedCharacter = $vm.Characters[1]
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$model.Current.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
    CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='REF-REPLY'; Narration='PRIVATE'
}
$vm.SelectedCharacter = $vm.Characters[0]
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
$model.Current.Dialogues[0].Text = 'REF-VOICE'
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$model.Current.BeforeSpeech.Adopted = @('REF-BEFORE')
$model.Current.AfterSpeech.Drafts[1].Text = 'REF-AFTER'
foreach ($line in 'PRIVATE1','PRIVATE2') {
    $model.Current.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue=$line})
}
$vm.PartnerDialogue.SelectedPartner = $vm.Characters[2]
$vm.PartnerDialogue.Current.Drafts[2].Text = 'REF-CUSTOMER'
$vm.PartnerDialogue.Current.Adopted = @('customer-a','customer-b','customer-c')
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[2]
foreach ($i in 0..2) { $model.DraftSlots[$i].EmployeeDialogue = "done$i" }
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
$voice = $model.References[0]
$line = $model.ReferenceOptions($voice) | Where-Object Text -eq 'REF-VOICE'
Assert ($model.SelectReference($voice,$line)) 'Set single reference'
$preview = $model.PreviewBatchReferences($false)
$p = $preview[0]
Assert ($p.Rows.Count -eq 47 -and $p.Summary -match '139案' -and $p.Rows[0].Missing -eq 1) "Exclude full cells $($p.Summary)"
Assert ($p.Rows[0].Status -eq '参考なし') 'Independent of single selection'
$p.Slots[0].Selected = $p.Slots[0].Options | Where-Object Label -match 'REF-VOICE'
Assert ($p.Rows[-1].Detail -match 'REF-VOICE') 'Share voice'
$p.Slots[1].Selected = $p.Slots[1].Options[1]
$p.Slots[2].Selected = $p.Slots[2].Options[2]
$p.Slots[3].Selected = $p.Slots[3].Options[1]
Assert ($p.Rows[0].Detail -match 'REF-REPLY' -and $p.Rows[0].Detail -match 'customer-b' -and $p.Rows[0].Detail -match 'REF-BEFORE' -and $p.Rows[0].Detail -notmatch 'PRIVATE|REF-CUSTOMER') 'Adopted lines by number only'
Assert ($p.Slots[4].Options.Count -eq 1 -and $p.Rows[1].Held -and $p.Summary -match '保留 46セル') 'Hold missing references'
$p.AllowMissing = $true
Assert ($p.Rows[1].Status -eq '参考なし' -and $p.Summary -match '参考あり 1・参考なし 46') 'Allow fallback'
$partner = $vm.PartnerDialogue.PreviewBatchReferences()[0]
$partner.Slots[2].Selected = $partner.Slots[2].Options[1]
Assert ($partner.Rows[0].Missing -eq 2 -and $partner.Rows[0].Detail -match 'REF-REPLY') 'Partner preview'
$both = $model.PreviewBatchReferences($true)
Assert ($both.Count -eq 2 -and $both[1].Rows[0].Missing -eq 2) 'Narration counts'
$both[0].Slots[3].Selected = $both[0].Slots[3].Options[1]
Assert ($both[0].Rows[0].Detail -match 'customer-a' -and $both[1].Rows[0].Status -eq '参考なし') 'Independent narration settings'
$model.NarrationMode = 'after'
Assert ($model.PreviewBatchReferences($true)[0].Title -match '発言後の描写') 'Narration scope'
$window = [PromptMatrixStudio.Views.BatchReferenceWindow]::new($preview)
try {
    $window.Content.Measure([Windows.Size]::new(1040,760))
    $window.Content.Arrange([Windows.Rect]::new(0,0,1040,760))
    $window.Content.UpdateLayout()
    [Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::Background)
    function Find-PreviewControl($root,$type) {
        if ($root -is $type) { return $root }
        for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($root); $i++) {
            $child = [Windows.Media.VisualTreeHelper]::GetChild($root,$i)
            $found = Find-PreviewControl $child $type
            if ($found) { return $found }
        }
    }
    $start = $window.FindName('StartBatch')
    Assert ($start.Visibility -eq 'Visible' -and $start.DataContext -eq $p -and $start.IsEnabled) 'Employee generation button bound'
    $tabs = $window.Content.Children[2]
    Assert ($tabs.SelectedIndex -eq 0 -and $tabs.SelectedItem -eq $p) "Preview tab $($tabs.SelectedIndex) $($tabs.Items.Count)"
    $grid = Find-PreviewControl $tabs ([Windows.Controls.DataGrid])
    Assert ($grid.Items.Count -eq 47 -and $grid.SelectedIndex -eq 0) "Preview grid $($grid.SelectedIndex)"
    $combo = Find-PreviewControl $tabs ([Windows.Controls.ComboBox])
    $combo.SelectedIndex = 0
    Assert ($p.Rows[0].Detail -notmatch 'REF-VOICE') 'UI updates shared sample'
} finally { $window.Close() }
$otherWindow = [PromptMatrixStudio.Views.BatchReferenceWindow]::new($both)
Assert ($otherWindow.FindName('StartBatch').IsEnabled) 'Narration batch enabled'
$otherWindow.Close()
$otherWindow = [PromptMatrixStudio.Views.BatchReferenceWindow]::new([PromptMatrixStudio.ViewModels.BatchReferencePreview[]]@($partner))
Assert ($otherWindow.FindName('StartBatch').IsEnabled) 'Partner batch enabled'
$otherWindow.Close()
Assert ($voice.Selected -eq $line -and $model.Current.TextDrafts[0].EmployeeDialogue -eq 'PRIVATE1' -and $model.Current.BeforeSpeech.Adopted[0] -eq 'REF-BEFORE' -and $vm.ResponseHistory.Items.Count -eq 0) 'Preview is read-only'
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name = 'other'
$other = $model.PreviewBatchReferences($false)[0]
$other.Slots[1].Selected = $other.Slots[1].Options[1]
Assert ($other.Rows.Count -eq 48 -and $other.Rows[0].Detail -match 'REF-REPLY' -and $other.Rows[1].Held) 'Match across interactions'
'Batch reference preview checks passed'

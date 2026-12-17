$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/IndependentAdoption-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $dir 'characters.json'))
$export = $vm.DataExport
$export.OutputDirectory = Join-Path $dir 'packages'
$store = [PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $dir 'generated'))
$png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=')
function Assert($ok,$label) {
    if (!$ok) { throw "$label $($export.InteractionInspection) $($export.AllInspection)" }
}
$vm.AddCharacter.Execute($null)
$vm.SelectedCharacter.Name='Employee'
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name='Tea'
function Select-Target($model) {
    $model.Matrix.SelectedCell=@($model.Matrix.Cells | Where-Object {$_.Action.Id -eq 'match_partner' -and $_.Reaction.Id -eq 'confused'})[0]
}
Select-Target $vm
$gallery=$vm.ImageGallery
$cell=$vm.InteractionText.Current
$export.IncludeMatchPartner=$true
function Check-Missing($reason) {
    Assert (!$export.TryExport() -and $export.Message.Contains($reason)) "v1 $($export.Message)"
    Assert (!$export.TryPrepareNormalPlay($true) -and $export.Message.Contains($reason)) "v2 $($export.Message)"
    foreach ($independent in $false,$true) {
        $export.UseIndependentText=$independent
        Assert (!$export.TryPrepareInteraction($true) -and $export.InteractionInspection.Contains($reason)) 'Single'
        Assert (!$export.TryPrepareAll($true) -and ($export.AllIssues.Reason -join ' ').Contains($reason) -and $export.AllInspection.Contains('採用済み 0 セル')) 'All'
    }
    Assert (!(Test-Path $export.OutputDirectory)) 'No output'
}
$a=$vm.Matrix.CaptureGenerationTarget()
$store.SaveImage($a,$png)
$gallery.Refresh()
$gallery.AdoptImage.Execute($null)
$loaded=[PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $dir 'characters.json'))
Select-Target $loaded
Assert ($loaded.InteractionText.Current.Adoption.HasImage -and !$loaded.InteractionText.Current.Adoption.HasDialogue) 'Image only persisted'
Check-Missing '従業員のセリフが未採用'
$b=$vm.Matrix.CaptureGenerationTarget()
$store.SaveImage($b,$png)
$gallery.Refresh()
$gallery.SelectedCandidate=@($gallery.Candidates | Where-Object {$_.Candidate.Id -eq $b.Id})[0]
Assert ($gallery.AdoptImage.CanExecute($null)) 'Second selected'
$cell.Dialogues[0].Text='hello'
$editor=$vm.EmployeeEditor
$editor.Choices[0].Selected=$true
$editor.Adopt.Execute($null)
Assert ($cell.Adoption.Complete -and $cell.Adoption.CandidateId -eq $a.Id) 'Unadopted preview ignored'
Assert ($gallery.TryReadoptNarrations($cell.Adoption,@('legacy'))) 'Legacy'
$gallery.AdoptImage.Execute($null)
Assert ($cell.Adoption.CandidateId -eq $b.Id -and $cell.Adoption.Narration -eq 'legacy' -and $cell.Adoption.Dialogue -eq 'hello') 'Image swap'
$gallery.ReleaseImage.Execute($null)
Assert (!$cell.Adoption.HasImage -and $cell.Adoption.Narration -eq 'legacy') 'Dialogue retained'
Check-Missing '画像が未採用'
New-Item -ItemType Directory (Join-Path $dir 'cell-texts.json.tmp') | Out-Null
$editor.Release.Execute($null)
Assert ($cell.Adoption.HasDialogue) 'Save failure rollback'
'Independent adoption checks passed'

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Patterns-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($vm.InteractionText.Message) $($vm.PartnerDialogue.Message)" } }
$path = Join-Path $dir 'characters.json'
function Open-Fixture { [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path) }
function Save-Fixture { Assert ($vm.InteractionText.TrySave() -and $vm.PartnerDialogue.TrySave()) 'Save' }
$vm = Open-Fixture
foreach ($role in 'employee','customer') {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = $role
    $vm.SelectedCharacter.StudioRole = $role
}
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name = 'scene'
$vm.SelectedCharacter = $vm.Characters[0]
$cell = $vm.InteractionText.Current
$cell.BeforeSpeech.Adopted = @('first','second','third')
$cell.AfterSpeech.Adopted = @('after')
$vm.PartnerDialogue.Current.Adopted = @('partner')
$cell.TextInstruction = 'employee-only'
$cell.Dialogues.AddText('employee') | Out-Null
Save-Fixture
# Reproduce pre-5-B records with adopted lines but no pattern property.
foreach ($name in 'cell-texts.json','partner-dialogues.json') {
    $file = Join-Path $dir $name
    $rows = Get-Content $file -Raw | ConvertFrom-Json -NoEnumerate
    foreach ($row in $rows) {
        $sets = if ($row.BeforeSpeech) { $row.BeforeSpeech,$row.AfterSpeech } else { $row }
        foreach ($set in $sets) { $set.PSObject.Properties.Remove('Patterns') }
    }
    ConvertTo-Json -InputObject $rows -Depth 40 | Set-Content $file
}
$vm = Open-Fixture
$cell = $vm.InteractionText.Current
Assert ($cell.TextInstruction -eq 'employee-only' -and !$cell.BeforeSpeech.TextInstruction) 'No instruction inheritance'
Assert (($cell.BeforeSpeech.Patterns.Text -join ',') -eq 'first,second,third') 'Adoption order'
Assert ($cell.AfterSpeech.Patterns[0].Text -eq 'after' -and $vm.PartnerDialogue.Current.Patterns[0].Text -eq 'partner') 'Other migration'
foreach ($patterns in $cell.Dialogues,$cell.BeforeSpeech.Patterns,$cell.AfterSpeech.Patterns,$vm.PartnerDialogue.Current.Patterns) {
    $patterns.Add([PromptMatrixStudio.Models.DialoguePattern]::new())
    $size = $patterns.Count
    $line = $patterns.AddText(' example ')
    Assert ($patterns.Count -eq $size -and $line.Text -eq 'example') 'Reuse blank'
    Assert ($line -eq $patterns.AddText('example') -and !$patterns.AddText('  ') -and $size -eq $patterns.Count) 'Avoid duplicates'
}
foreach ($index in 2..4) {
    $options = $vm.InteractionText.ReferenceOptions($vm.InteractionText.References[$index])
    Assert (@($options | Where-Object { $_.Source -match 'パターン' -and $_.Text -eq 'example' }).Count -eq 1) "Pattern reference $index"
}
$cell.BeforeSpeech.Patterns.Clear()
$vm.PartnerDialogue.Current.Patterns.Clear()
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
$before,$after = $vm.InteractionText.NarrationEditors
$before.TextInstruction = 'before-only'
$after.TextInstruction = 'after-only'
$vm.PartnerDialogue.Current.Patterns.AddText('pattern-only') | Out-Null
Save-Fixture
$vm = Open-Fixture
$cell = $vm.InteractionText.Current
Assert ($cell.BeforeSpeech.Patterns.Count -eq 0 -and $cell.BeforeSpeech.Adopted.Length -eq 3) 'Keep empty list and adoption'
Assert ($vm.PartnerDialogue.Current.Patterns.Count -eq 0 -and $vm.PartnerDialogue.Current.Adopted[0] -eq 'partner') 'No reimport'
Assert ($cell.Dialogues[0].Text -eq 'employee' -and $cell.AfterSpeech.Patterns[1].Text -eq 'example') 'Saved patterns'
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
$before,$after = $vm.InteractionText.NarrationEditors
Assert ($before.TextInstruction -eq 'before-only' -and $after.TextInstruction -eq 'after-only') 'Instruction-only reload'
Assert ($vm.PartnerDialogue.Current.Patterns[0].Text -eq 'pattern-only') 'Pattern-only reload'
'Pattern checks passed'

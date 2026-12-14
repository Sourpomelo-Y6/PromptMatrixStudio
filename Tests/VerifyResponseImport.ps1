$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Import-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($history.DestinationLabel) $($history.ImportMessage)" } }
$path = Join-Path $dir 'characters.json'
$log = Join-Path $dir 'llm-responses.jsonl'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
foreach ($role in 'employee','customer','player') {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = "new-$role"
    $vm.SelectedCharacter.StudioRole = $role
}
foreach ($name in 'other','target') {
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = $name
}
$target = $vm.InteractionList.SelectedInteraction
$cell = $vm.Matrix.Cells[8]
Assert ($vm.TrySave() -and $vm.InteractionList.TrySave()) 'Save fixture'
$kinds = '従業員のセリフ','地の文','描写文','お客のセリフ','プレイヤーのセリフ'
$broken = '{"EmployeeDialogue": "今日は楽しかったですね。'
foreach ($i in 0..4) {
    $person = $vm.Characters[[Math]::Max(0,$i-2)]
    $record = @{
        Started=[DateTimeOffset]::UtcNow.AddMinutes(-$i); PersonId=$person.Id; InteractionId=$target.Id
        ActionId=$cell.Action.Id; ReactionId=$cell.Reaction.Id; Kind=$kinds[$i]; Raw=$broken
        Person='old name'; Failed=$true; Result='JSON解析失敗'; Reason='original'; Batch=($i -gt 0)
    }
    Add-Content -LiteralPath $log -Value ($record | ConvertTo-Json -Compress) -Encoding utf8
}
$hash = (Get-FileHash $log).Hash
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$history = $vm.ResponseHistory
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
$rows = $window.FindName('ResponseRows')
$tab = $rows.Parent.Parent
$raw = $window.FindName('ResponseRaw')
$editor = $window.FindName('ResponseEditor')
function Update-Panel {
    $window.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Invoke-Button($name) {
    $window.FindName($name).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    Update-Panel
}
try {
    $tab.IsSelected = $true
    Update-Panel
    foreach ($i in 0..4) {
        $vm.SelectedCharacter = $vm.Characters[2]
        $vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[0]
        $tab.IsSelected = $true
        $rows.SelectedIndex = $i
        Update-Panel
        Assert (!$editor.Text -and $history.Selected.Kind -eq $kinds[$i] -and $history.DestinationLabel.Contains('new-')) "Reset and current name $i"
        Assert (!$history.AddCandidate() -and $history.ImportMessage.Contains('入力')) "Blank $i"
        $raw.Select($broken.IndexOf('今日'), '今日は楽しかったですね。'.Length)
        Invoke-Button 'UseResponseSelection'
        Assert ($editor.Text -ceq '今日は楽しかったですね。') "Partial transfer $i"
        $editor.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,"  edited-$i  ")
        Invoke-Button 'OpenResponseCell'
        $expected = @('EmployeeTab','NarrationTab','NarrationTab','PartnerTab','PartnerTab')[$i]
        Assert ($window.FindName($expected).IsSelected -and $vm.Matrix.SelectedCell.Action.Id -eq $cell.Action.Id -and $vm.Matrix.SelectedCell.Reaction.Id -eq $cell.Reaction.Id -and $vm.InteractionList.SelectedInteraction.Id -eq $target.Id) "Navigation $i"
        $entry = $vm.InteractionText.Current
        if ($i -eq 0) {
            $blank = [PromptMatrixStudio.Models.SceneTextDraft]@{ImagePrompt='tag';Narration='legacy'}
            $entry.TextDrafts.Add($blank)
            $entry.QueuedImageDraftId = $blank.Id
            $entry.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
                CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='main'
                AdditionalText=@([PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue='two'},[PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue='adopted'})
            }
        } else {
            $set = switch ($i) { 1 {$entry.BeforeSpeech} 2 {$entry.AfterSpeech} default {$vm.PartnerDialogue.Current} }
            if ($i -gt 2) { Assert ($set.PartnerId -eq $history.Selected.PersonId) "Partner $i" }
            $set.Adopted = @('adopted')
        }
        $vm.InteractionList.SelectedInteraction = $vm.InteractionList.Interactions[0]
        $tab.IsSelected = $true
        Update-Panel
        Assert ($history.EditedText.Trim() -eq "edited-$i" -and $history.DestinationLabel.Contains('空き 3')) "Keep edit $i"
        $history.EditedText = ' adopted '
        Assert (!$history.AddCandidate() -and $history.ImportMessage.Contains('重複')) "Reject adoption $i"
        $history.EditedText = " edited-$i "
        Invoke-Button 'AddResponseCandidate'
        Assert ($history.DestinationLabel.Contains('空き 2') -and $history.ImportMessage.Contains('追加しました')) "Added $i"
        Assert (!$history.AddCandidate() -and $history.ImportMessage.Contains('重複')) "Reject draft $i"
        if ($i -eq 0) {
            Assert ($entry.TextDrafts[0].EmployeeDialogue -ceq 'edited-0' -and $entry.TextDrafts[0].Id -eq $blank.Id -and $entry.QueuedImageDraftId -eq $blank.Id -and $entry.TextDrafts[0].Narration -eq 'legacy' -and $entry.Adoption.Dialogue -eq 'main') 'Keep image link and old draft'
        } else {
            Assert ($set.Drafts[0].Text -ceq "edited-$i" -and $set.Adopted[0] -eq 'adopted') "Correct slot $i"
        }
        foreach ($line in 'next','last') { $history.EditedText=$line; Assert ($history.AddCandidate()) "Fill $i" }
        $history.EditedText='over'
        Assert (!$history.AddCandidate() -and $history.ImportMessage.Contains('3枠')) "Full $i"
        Assert ($raw.Text -ceq $broken -and $history.Selected.Reason -ceq 'original') "Immutable $i"
    }
    Assert (!(Test-Path (Join-Path $dir 'cell-texts.json')) -and !(Test-Path (Join-Path $dir 'partner-dialogues.json'))) 'No implicit save'
    Assert ($vm.InteractionText.TrySave() -and $vm.PartnerDialogue.TrySave()) 'Normal save'
    $saved = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $saved.SelectedCharacter = $saved.Characters[0]
    $saved.InteractionList.SelectedInteraction = $saved.InteractionList.Interactions[1]
    $saved.Matrix.SelectedCell = $saved.Matrix.Cells[8]
    $savedEntry = $saved.InteractionText.Current
    Assert ($savedEntry.TextDrafts[0].EmployeeDialogue -eq 'edited-0' -and $savedEntry.Adoption.AdditionalText[1].EmployeeDialogue -eq 'adopted' -and $savedEntry.QueuedImageDraftId -eq $blank.Id) 'Reload employee'
    Assert ($savedEntry.BeforeSpeech.Drafts[0].Text -eq 'edited-1' -and $savedEntry.AfterSpeech.Drafts[0].Text -eq 'edited-2') 'Reload narration positions'
    foreach ($i in 0..1) {
        $saved.PartnerDialogue.SelectedPartner = $saved.PartnerDialogue.Partners[$i]
        Assert ($saved.PartnerDialogue.Current.Drafts[0].Text -eq "edited-$($i+3)" -and $saved.PartnerDialogue.Current.Adopted[0] -eq 'adopted') 'Reload partner'
    }
    $vm.Characters[2].StudioRole='customer'
    Assert (!$history.OpenSource() -and !$history.AddCandidate() -and $history.ImportMessage.Contains('役割')) 'Changed role'
    $vm.Characters[2].StudioRole='player'
    $vm.InteractionList.Interactions[1].Actions[1].Enabled=$false
    Assert (!$history.OpenSource() -and !$history.AddCandidate() -and $history.ImportMessage.Contains('無効')) 'Disabled action'
    $vm.InteractionList.Interactions.RemoveAt(1)
    Assert (!$history.OpenSource() -and !$history.AddCandidate() -and $raw.Text -ceq $broken) 'Missing interaction'
    Assert ((Get-FileHash $log).Hash -eq $hash) 'Original log'
    'All five response import and navigation checks passed'
} finally { $window.Close() }

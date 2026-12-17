$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Regeneration-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($model.NarrationStatus) $($partner.Message)" } }
$dispatcher = [Windows.Threading.Dispatcher]::CurrentDispatcher
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new($dispatcher))
function Wait-ResponseTask($task) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!$task.IsCompleted) {
        $dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::Background)
        Assert ($timer.Elapsed.TotalSeconds -lt 8) 'Timed out'
        Start-Sleep -Milliseconds 5
    }
    $task.GetAwaiter().GetResult()
}
function Send-Content($context, $content) {
    $json = @{choices=@(@{message=@{content=($content | ConvertTo-Json)}})} | ConvertTo-Json -Depth 6
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    $context.Response.Close($bytes, $false)
}
$path = Join-Path $dir 'characters.json'
$portProbe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$portProbe.Start()
$url = "http://127.0.0.1:$($portProbe.LocalEndpoint.Port)/"
$portProbe.Stop()
$listener = [Net.HttpListener]::new()
$listener.Prefixes.Add($url)
try {
    $listener.Start()
    function Receive-Prompt($required, $excluded) {
        $ctx = Wait-ResponseTask ($listener.GetContextAsync())
        $body = [IO.StreamReader]::new($ctx.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        $prompt = $body.messages.content -join ' '
        foreach ($marker in $required) {
            Assert ($prompt.Contains($marker)) "Missing $marker in $prompt"
        }
        Assert ($prompt -notmatch $excluded) "Unexpected $excluded in $prompt"
        return $ctx
    }
    function Select-Source($preview,$index,$pattern) {
        $slot = $preview.Slots[$index]
        $matchesFound = @($slot.Options | Where-Object Label -match $pattern)
        Assert ($matchesFound.Count -eq 1) "Expected one $pattern option for $($slot.Label)"
        $slot.Selected = $matchesFound[0]
    }
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    foreach ($role in 'employee','customer','player') {
        $vm.AddCharacter.Execute($null)
        $vm.SelectedCharacter.Name = $role
        $vm.SelectedCharacter.StudioRole = $role
    }
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = 'scene'
    $vm.SelectedCharacter = $vm.Characters[0]
    $model = $vm.InteractionText
    $partner = $vm.PartnerDialogue
    $model.TextServer = $url
    $model.TextModel = 'mock'
    function Next-Request { Wait-ResponseTask ($listener.GetContextAsync()) }
    $partner.SelectedPartner = $vm.Characters[1]
    foreach ($i in 0..47) {
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$i]
        foreach ($j in 0..2) {
            $model.DraftSlots[$j].EmployeeDialogue = "old-$i-$j"
            $partner.Current.Drafts[$j].Text = "customer-$i-$j"
            $model.Current.BeforeSpeech.Drafts[$j].Text = "before-$i-$j"
            $model.Current.AfterSpeech.Drafts[$j].Text = "after-$i-$j"
        }
    }
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $cell = $model.Current
    $cell.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='employee-adopted'}
    $cell.BeforeSpeech.Adopted = @('before-adopted')
    $cell.AfterSpeech.Adopted = @('after-adopted')
    $cell.TextInstruction = 'employee-only'
    $cell.BeforeSpeech.TextInstruction = 'guide-before'
    $cell.AfterSpeech.TextInstruction = 'guide-after'
    $cell.BeforeSpeech.Patterns.AddText('keep-pattern') | Out-Null
    $partner.Current.TextInstruction = 'regen-guide'
    $partner.Current.Adopted = @('customer-adopted')
    $model.DraftSlots[0].ImagePrompt = 'image-tag'
    $id = $model.DraftSlots[0].Draft.Id
    $cell.QueuedImageDraftId = $id
    $task = $model.RegenerateCellAsync()
    Assert (!$vm.EmployeeEditor.Regenerate.CanExecute($null)) 'No simultaneous replacement'
    Send-Content (Receive-Prompt @('employee-only') 'guide-before|guide-after') @{EmployeeDialogue='single-one'}
    Send-Content (Next-Request) @{Wrong='invalid'}
    Send-Content (Next-Request) @{EmployeeDialogue='single-three'}
    Wait-ResponseTask $task
    Assert (($cell.TextDrafts.EmployeeDialogue -join ',') -eq 'single-one,old-0-1,single-three') 'Only successful slots replaced'
    Assert ($cell.TextDrafts[0].Id -eq $id -and $cell.TextDrafts[0].ImagePrompt -eq 'image-tag' -and $cell.QueuedImageDraftId -eq $id -and $cell.Adoption.Dialogue -eq 'employee-adopted') 'Single regeneration keeps metadata'
    Assert ($model.EmployeeReport.Retry.CanExecute($null)) 'Retry failed slot'
    $model.EmployeeReport.Retry.Execute($null)
    Send-Content (Next-Request) @{EmployeeDialogue='single-two'}
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!$model.RegenerateCell.CanExecute($null)) {
        $dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::Background)
        Assert ($timer.Elapsed.TotalSeconds -lt 8) 'Retry timed out'
    }
    Assert (($cell.TextDrafts.EmployeeDialogue -join ',') -eq 'single-one,single-two,single-three') 'Retry only pending slots'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    Assert (!$model.UndoCellRegeneration.CanExecute($null) -and $model.Current.TextDrafts[0].EmployeeDialogue -eq 'old-1-0') 'Other cell protected'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $model.DraftSlots[1].EmployeeDialogue = 'edited'
    $model.UndoCellRegeneration.Execute($null)
    Assert (($cell.TextDrafts.EmployeeDialogue -join ',') -eq 'old-0-0,edited,old-0-2') 'Undo preserves edits'
    $model.DraftSlots[1].EmployeeDialogue = 'old-0-1'
    $task = $model.RegenerateCellAsync()
    $ctx = Next-Request
    $model.DraftSlots[0].EmployeeDialogue = 'manual'
    Send-Content $ctx @{EmployeeDialogue='discard'}
    $pending = Next-Request
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert (($cell.TextDrafts.EmployeeDialogue -join ',') -eq 'manual,old-0-1,old-0-2') 'Protect edits during regeneration and cancellation'
    $model.DraftSlots[0].EmployeeDialogue = 'old-0-0'
    Assert ($partner.TrySave()) 'Save partner fixture'
    $p = $model.PreviewBatchReferences($false)[0]
    Assert (!$p.CanStart -and !$model.GenerateBatch.CanExecute($null)) 'No missing slots'
    $window = [PromptMatrixStudio.Views.BatchReferenceWindow]::new([PromptMatrixStudio.ViewModels.BatchReferencePreview[]]@($p))
    $window.FindName('Scope').SelectedIndex = 1
    Assert ($p.ReplacementCount -eq 144 -and $window.FindName('StartBatch').IsEnabled) 'Full grid available'
    $window.Close()
    $model.DraftSlots[0].EmployeeDialogue = 'stale'
    Assert ($model.GenerateReferenceBatchAsync($p).IsCompleted -and $model.GenerationMessage -match '再確認') 'Reject stale grid'
    $model.DraftSlots[0].EmployeeDialogue = 'old-0-0'
    $task = $model.GenerateReferenceBatchAsync($p)
    foreach ($i in 0..47) {
        foreach ($j in 0..2) {
            if ($i -eq 0 -and $j -eq 1) { Send-Content (Next-Request) @{Wrong='invalid'} }
            else { Send-Content (Next-Request) @{EmployeeDialogue="new-$i-$j"} }
        }
    }
    Wait-ResponseTask $task
    Assert ($model.EmployeeReport.Rows.Count -eq 144 -and $model.EmployeeReport.Summary -match '成功 143') '48 full cells'
    Assert (($cell.TextDrafts.EmployeeDialogue -join ',') -eq 'new-0-0,old-0-1,new-0-2') 'Failed slot retained'
    Assert ($cell.Adoption.Dialogue -eq 'employee-adopted' -and $cell.TextDrafts[0].Id -eq $id -and $cell.QueuedImageDraftId -eq $id -and $cell.TextDrafts[0].ImagePrompt -eq 'image-tag') 'Adoption, ID and tags preserved'
    $backup = Get-ChildItem (Join-Path $dir 'employee-batch-references/*.backups/*.json')
    Assert (($backup | Get-Content -Raw | ConvertFrom-Json).Cells[0].Lines[0] -eq 'old-0-0') 'Archive original'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.SelectedCharacter = $vm.Characters[0]
    $model = $vm.InteractionText
    $partner = $vm.PartnerDialogue
    $partner.SelectedPartner = $vm.Characters[1]
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $p = $model.PreviewBatchReferences($false)[0]
    $p.Mode = 'Resume'
    Assert ($p.ReplacementCount -eq 1 -and $p.Rows.Count -eq 1) "Resume $($p.Summary)"
    $task = $model.GenerateReferenceBatchAsync($p)
    Send-Content (Next-Request) @{EmployeeDialogue='new-0-1'}
    Wait-ResponseTask $task
    Assert ($model.Current.TextDrafts[1].EmployeeDialogue -eq 'new-0-1') 'Resume failed slot'
    $p = $model.PreviewBatchReferences($false)[0]
    $p.Mode = 'Resume'
    Assert (!$p.CanStart) 'Completed plan cannot repeat'
    $p.Mode = 'Regenerate'
    Assert ($p.Rows[0].Detail.Contains('old-0-0') -and $p.Rows[0].Detail.Contains('new-0-0')) 'Compare previous and current'
    $p = $partner.PreviewBatchReferences()[0]
    $p.Mode = 'Regenerate'
    Select-Source $p 2 'employee'
    Assert ($p.ReplacementCount -eq 3) 'Hold missing references'
    $task = $partner.GenerateReferenceBatchAsync($p)
    Send-Content (Receive-Prompt @('employee-adopted','regen-guide') 'customer-0-') @{PartnerDialogue='new-customer'}
    $ctx = Next-Request
    $partner.Current.Drafts[1].Text = 'manual'
    Send-Content $ctx @{PartnerDialogue='discard'}
    $pending = Next-Request
    $partner.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert (($partner.Current.Drafts.Text -join ',') -eq 'new-customer,manual,customer-0-2') 'Mid-run edit and stop'
    $p = $partner.PreviewBatchReferences()[0]
    $p.Mode = 'Resume'
    Assert ($p.ReplacementCount -eq 1) 'Exclude manual edits and held cells'
    $task = $partner.GenerateReferenceBatchAsync($p)
    Send-Content (Next-Request) @{PartnerDialogue='last-customer'}
    Wait-ResponseTask $task
    Assert ($partner.Current.Adopted[0] -eq 'customer-adopted' -and $partner.Current.Drafts[2].Text -eq 'last-customer') 'Partner resume'
    $plans = $model.PreviewBatchReferences($true)
    foreach ($plan in $plans) {
        $plan.Mode = 'Regenerate'
        Select-Source $plan 2 'employee'
    }
    $task = $model.GenerateNarrationReferenceBatchAsync($plans)
    Send-Content (Receive-Prompt @('employee-adopted','Narration','guide-before') 'guide-after|employee-only') @{Narration='new-before-0'}
    $pending = Next-Request
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($model.Current.BeforeSpeech.Drafts[0].Text -eq 'new-before-0' -and $model.Current.BeforeSpeech.Drafts[1].Text -eq 'before-0-1' -and $model.Current.AfterSpeech.Drafts[0].Text -eq 'after-0-0') 'Stop both narration sides after one success'
    $plans = $model.PreviewBatchReferences($true)
    foreach ($plan in $plans) { $plan.Mode = 'Resume' }
    Assert (($plans.ReplacementCount -join ',') -eq '2,3') 'Resume remaining narration slots only'
    $task = $model.GenerateNarrationReferenceBatchAsync($plans)
    foreach ($kind in 'before','after') {
        $start = if ($kind -eq 'before') { 1 } else { 0 }
        foreach ($i in $start..2) {
            $other = if ($kind -eq 'before') { 'after' } else { 'before' }
            $ctx = Receive-Prompt @('employee-adopted','Narration',"guide-$kind") "before-0-|after-0-|guide-$other|employee-only"
            Send-Content $ctx @{Narration="new-$kind-$i"}
        }
    }
    Wait-ResponseTask $task
    Assert ($model.Current.BeforeSpeech.Patterns[0].Text -eq 'keep-pattern') 'Preserve pattern during regeneration'
    Assert ($model.Current.BeforeSpeech.Drafts[2].Text -eq 'new-before-2' -and $model.Current.AfterSpeech.Drafts[2].Text -eq 'new-after-2') 'Both narration sets'
    Assert ($model.Current.BeforeSpeech.Adopted[0] -eq 'before-adopted' -and $model.Current.AfterSpeech.Adopted[0] -eq 'after-adopted') 'Keep adoptions'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    Assert ($model.Current.BeforeSpeech.Drafts[0].Text -eq 'before-1-0' -and $partner.Current.Drafts[2].Text -eq 'customer-1-2') 'Held cells untouched'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $p = $model.PreviewBatchReferences($false)[0]
    $p.Mode = 'Regenerate'
    $task = $model.GenerateReferenceBatchAsync($p)
    $ctx = Next-Request
    New-Item -ItemType Directory (Join-Path $dir 'cell-texts.json.tmp') | Out-Null
    Send-Content $ctx @{EmployeeDialogue='cannot-save'}
    Wait-ResponseTask $task
    Assert ($model.Current.TextDrafts[0].EmployeeDialogue -eq 'new-0-0' -and $model.EmployeeReport.Rows[0].Description -match '保存失敗') 'Rollback on persistence error'
    'Text regeneration checks passed'
} finally {
    $listener.Close()
}

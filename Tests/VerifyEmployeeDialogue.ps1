$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Dialogue-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($model.GenerationMessage) $($model.Message)" } }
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
function Send-Dialogue($line, $expected) {
    $context = Wait-ResponseTask ($listener.GetContextAsync())
    $body = [IO.StreamReader]::new($context.Request.InputStream).ReadToEnd() | ConvertFrom-Json
    $prompt = $body.messages.content -join ' '
    Assert ($prompt -match 'EmployeeDialogue' -and $prompt -notmatch 'PRIVATE|CustomerDialogue|PlayerDialogue|Narration') 'Prompt fields'
    if ($expected) { Assert ($prompt.Contains($expected)) 'Missing prior dialogue' }
    $content = @{EmployeeDialogue=$line}
    if ($line -eq 'third') { $content.CustomerDialogue='ignored'; $content.Narration='ignored' }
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
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = 'Test'
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = 'Test'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $cell = $model.Current
    $cell.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='old'; Narration='old'}
    $cell.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue='first'; CustomerDialogue='PRIVATE'; PlayerDialogue='PRIVATE'; PreDialogueNarration='PRIVATE'; Narration='PRIVATE'})
    $blank = [PromptMatrixStudio.Models.SceneTextDraft]@{ImagePrompt='tag'; Narration='PRIVATE'}
    $cell.TextDrafts.Add($blank)
    $cell.QueuedImageDraftId = $blank.Id
    $task = $model.GenerateDraftsAsync()
    Send-Dialogue ' first ' 'first'
    Send-Dialogue ' ' 'first'
    Wait-ResponseTask $task
    Assert (!$cell.TextDrafts[1].EmployeeDialogue -and $cell.TextDrafts.Count -eq 2) 'Duplicate and blank'
    $task = $model.GenerateDraftsAsync()
    Send-Dialogue 'second' 'first'
    Send-Dialogue 'third' 'second'
    Wait-ResponseTask $task
    Assert ($cell.TextDrafts.Count -eq 3 -and $cell.TextDrafts[1].Id -eq $blank.Id -and $cell.TextDrafts[1].Narration -eq 'PRIVATE' -and $cell.TextDrafts[1].ImagePrompt -eq 'tag') 'Fill existing slot'
    $draft = $cell.TextDrafts[2]
    foreach ($key in 'CustomerDialogue','PlayerDialogue','PreDialogueNarration','Narration') {
        Assert (!$draft.$key) "Unexpected $key"
        $cell.$key = 'keep'
    }
    $model.UseDraft.Execute($draft)
    Assert ($cell.Dialogues.Text -contains 'third') 'Apply dialogue'
    foreach ($key in 'CustomerDialogue','PlayerDialogue','PreDialogueNarration','Narration') { Assert ($cell.$key -eq 'keep') "Lost $key" }
    $task = $model.GenerateBatchAsync()
    Send-Dialogue 'batch1'
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($model.GenerationMessage -match '中断') 'Stop batch'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    Assert ($model.Current.Adoption.Dialogue -eq 'old' -and $model.Current.TextDrafts[0].IsComplete -and $model.Current.QueuedImageDraftId -eq $blank.Id) 'Reload old data'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    Assert ($model.Current.TextDrafts.Count -eq 1) 'Checkpoint'
    $task = $model.GenerateBatchAsync()
    Send-Dialogue 'batch2' 'batch1'
    Send-Dialogue 'batch3' 'batch2'
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert (($model.Current.TextDrafts.EmployeeDialogue -join ',') -eq 'batch1,batch2,batch3') 'Resume'
    'Employee dialogue checks passed'
} finally {
    $listener.Close()
}

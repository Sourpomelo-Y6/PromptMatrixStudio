$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/ImageBatch-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($gen.BatchMessage) $($gen.Comfy.WorkflowMessage)" } }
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
$path = Join-Path $dir 'characters.json'
$portProbe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$portProbe.Start()
$url = "http://127.0.0.1:$($portProbe.LocalEndpoint.Port)/"
$portProbe.Stop()
$listener = [Net.HttpListener]::new()
$listener.Prefixes.Add($url)
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$model = $vm.InteractionText
$vm.AddCharacter.Execute($null)
$vm.SelectedCharacter.Name = 'employee'
$vm.InteractionList.AddInteraction.Execute($null)
$vm.InteractionList.SelectedInteraction.Name = 'tea'
$store = [PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $dir 'generated'))
$candidate = $vm.Matrix.CaptureGenerationTarget()
$store.SaveImage($candidate,[IO.File]::ReadAllBytes((Join-Path $repo 'Docs/MaterialComparison/InteractionTypes/tea/images/001_001.png')))
$vm.ImageGallery.Refresh()
foreach ($i in 1..3) {
    $model.Current.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue="employee$i"})
}
Assert ($vm.ImageGallery.TryAdoptThreeDrafts()) 'Adopt without legacy narration'

$original = Get-FileHash ($store.ImagePath($candidate))
$gen = $vm.ImageGeneration
$workflow = Join-Path $dir 'workflow.json'
Set-Content $workflow '{"1":{"class_type":"Test","inputs":{"positive":"p","negative":"n","seed":1}}}'
$gen.Comfy.ServerUrl = $url
Assert ($gen.Comfy.LoadWorkflow($workflow)) 'Load workflow'
$gen.Comfy.PositiveInput = $gen.Comfy.TextInputs[0]
$gen.Comfy.NegativeInput = $gen.Comfy.TextInputs[1]
$gen.Comfy.SeedInput = $gen.Comfy.IntegerInputs[0]
$gen.Seed = '42'
$gen.BasePositive = 'new prompt'
$count = $vm.Matrix.Cells.Count
Assert ($gen.PrepareBatchPlan() -and $gen.BatchPlan.Items.Count -eq ($count-1)) 'Default skips existing image'
$gen.CloseBatch.Execute($null)
$gen.PrepareAllCellsBatch.Execute($null)
Assert ($gen.BatchPlan.RegenerateAll -and $gen.BatchPlan.Items.Count -eq $count) 'Include generated cell'
Assert ($gen.BatchPlan.Items[0].Id -ne $candidate.Id -and $gen.BatchPlan.Items[0].WorkflowJson.Contains('new prompt')) 'Fresh candidate and settings'
Assert (!$gen.CanPrepareBatch) 'Protect open plan'
function Request($route) {
    $ctx = Wait-ResponseTask ($listener.GetContextAsync())
    Assert ($ctx.Request.Url.AbsolutePath -eq $route) "Expected $route got $($ctx.Request.Url)"
    return $ctx
}
function Respond($route,$body) {
    $ctx = Request $route
    $ctx.Response.Close([Text.Encoding]::UTF8.GetBytes($body),$false)
}
function Collect {
    Respond '/history/job' '{"job":{"outputs":{"1":{"images":[{"filename":"test.png"}]}}}}'
    $ctx = Request '/view'
    $ctx.Response.Close($png,$false)
}
$png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=')
try {
    $listener.Start()
    $task = $gen.RunBatchAsync()
    Respond '/prompt' '{"prompt_id":"job"}'
    Collect
    Respond '/prompt' '{"prompt_id":"job"}'
    $pending = Request '/history/job'
    $gen.StopBatch.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($gen.BatchPlan.State -eq 'Paused') 'Stop during collection'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $gen = $vm.ImageGeneration
    Assert ($gen.BatchPlan.RegenerateAll -and $gen.BatchPlan.Items[0].Status -eq 'Completed') 'Reload progress'
    $gen.Seed = '999'
    $task = $gen.RunBatchAsync()
    Collect
    for ($i=2; $i -lt $count; $i++) {
        Respond '/prompt' '{"prompt_id":"job"}'
        Collect
    }
    Wait-ResponseTask $task
    Assert ($gen.BatchPlan.State -eq 'Completed' -and $gen.BatchPlan.Items[-1].Seed -eq 42) 'Complete frozen plan'
    Assert ((Get-FileHash $original.Path).Hash -eq $original.Hash) 'Keep original bytes'
    Assert ($vm.InteractionText.Current.Adoption.CandidateId -eq $candidate.Id -and $vm.InteractionText.Current.Adoption.Dialogue -eq 'employee1') 'Keep adoption'
    Assert ($gen.PrepareBatchPlan() -and $gen.BatchPlan.Items.Count -eq 0) 'All cells now generated'
    $waiting = $vm.Matrix.CaptureGenerationTarget()
    $waiting.Status = 'Pending'
    $waiting.PromptId = 'waiting'
    $store.Save($waiting)
    $gen.PrepareAllCellsBatch.Execute($null)
    Assert ($gen.BatchPlan.SkippedPendingCount -eq 1 -and $gen.BatchPlan.Items.Count -eq ($count-1)) 'Avoid duplicate submission'
    "Image batch checks passed for $count cells"
} finally {
    $listener.Close()
}

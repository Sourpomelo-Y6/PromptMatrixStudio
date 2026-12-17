$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/ReferenceGeneration-' + [guid]::NewGuid().ToString('N'))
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
    $partner.SelectedPartner = $vm.Characters[2]
    $partner.Current.Adopted = @('PLAYER-INTENT')
    $partner.Current.Drafts[0].Text = 'PRIVATE-player'
    $partner.SelectedPartner = $vm.Characters[1]
    $partner.Current.Adopted = @('CUSTOMER-VOICE')
    $partner.Current.Drafts[0].Text = 'PRIVATE-customer'
    $cell = $model.Current
    $cell.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='EMPLOYEE-LINE'}
    $cell.BeforeSpeech.Adopted = @('BEFORE-REF')
    $cell.AfterSpeech.Adopted = @('AFTER-REF')
    foreach ($i in 0,1) {
        $cell.BeforeSpeech.Drafts[$i].Text = "PRIVATE-before$i"
        $cell.AfterSpeech.Drafts[$i].Text = "PRIVATE-after$i"
    }
    Assert ($model.TrySave()) 'Save employee fixture'
    $p = $partner.PreviewBatchReferences()[0]
    Select-Source $p 0 'CUSTOMER-VOICE'
    Select-Source $p 1 'player'
    foreach ($i in 2..4) { Select-Source $p $i 'employee' }
    Assert ($p.Summary -match '1セル・2案') 'Partner hold count'
    $task = $partner.GenerateReferenceBatchAsync($p)
    $required = '対象お客','PartnerDialogue','PLAYER-INTENT','CUSTOMER-VOICE','EMPLOYEE-LINE','BEFORE-REF','AFTER-REF'
    Send-Content (Receive-Prompt $required 'PRIVATE') @{PartnerDialogue='customer-result'}
    $pending = Receive-Prompt $required 'PRIVATE|customer-result'
    $partner.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($partner.Report.RetryLabel -match '再確認' -and $partner.Current.Adopted[0] -eq 'CUSTOMER-VOICE') 'Partner retry and adoption'

    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.SelectedCharacter = $vm.Characters[0]
    $model = $vm.InteractionText
    $partner = $vm.PartnerDialogue
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $partner.SelectedPartner = $vm.Characters[1]
    $p = $partner.PreviewBatchReferences()[0]
    Assert ($p.CanStart -and $p.Summary -match '1セル・1案') 'Partner reload'
    $task = $partner.GenerateReferenceBatchAsync($p)
    Send-Content (Receive-Prompt $required 'PRIVATE|customer-result') @{PartnerDialogue='customer-result'}
    Wait-ResponseTask $task
    Assert ($partner.Report.Rows[0].Description -match '重複') 'Partner duplicate'
    $task = $partner.GenerateReferenceBatchAsync($p)
    Send-Content (Receive-Prompt $required 'PRIVATE|customer-result') @{PartnerDialogue='customer-last'}
    Wait-ResponseTask $task
    Assert ($partner.Current.Drafts[2].Text -eq 'customer-last') 'Partner resume'
    $partner.SelectedPartner = $vm.Characters[2]
    $p = $partner.PreviewBatchReferences()[0]
    Assert ($p.Rows[0].Status -eq '参考なし') 'Partner isolation'
    Select-Source $p 1 'customer'
    $task = $partner.GenerateReferenceBatchAsync($p)
    foreach ($line in 'player-one','player-two') {
        Send-Content (Receive-Prompt @('対象プレイヤー','CUSTOMER-VOICE') 'PRIVATE|PLAYER-INTENT|EMPLOYEE-LINE') @{PartnerDialogue=$line}
    }
    Wait-ResponseTask $task
    Assert ($partner.Current.Drafts[2].Text -eq 'player-two') 'Player speaker'

    $plans = $model.PreviewBatchReferences($true)
    Select-Source $plans[0] 0 'BEFORE-REF'
    Select-Source $plans[0] 2 'employee'
    Select-Source $plans[1] 1 'AFTER-REF'
    Select-Source $plans[1] 3 'customer'
    $before = '発言直前の地の文のみ','BEFORE-REF','EMPLOYEE-LINE','Narration'
    $after = '発言直後の描写文のみ','AFTER-REF','CUSTOMER-VOICE','Narration'
    $model.NarrationMode = 'before'
    Assert ($model.GenerateNarrationReferenceBatchAsync($plans).IsCompleted -and $model.NarrationStatus -match '再確認') 'Reject changed mode'
    $model.NarrationMode = 'both'
    $task = $model.GenerateNarrationReferenceBatchAsync($plans)
    Send-Content (Receive-Prompt $before 'PRIVATE|AFTER-REF|CUSTOMER-VOICE') @{Narration='before-result'}
    $pending = Receive-Prompt $after 'PRIVATE|BEFORE-REF|EMPLOYEE-LINE|before-result'
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($model.NarrationBatchReport.RetryLabel -match '再確認') 'Narration retry'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.SelectedCharacter = $vm.Characters[0]
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $plans = $model.PreviewBatchReferences($true)
    Assert (!$plans[0].CanStart -and $plans[1].CanStart -and $plans[0].Summary -match '保留 47') 'Only after can resume'
    $task = $model.GenerateNarrationReferenceBatchAsync($plans)
    Send-Content (Receive-Prompt $after 'PRIVATE|BEFORE-REF|EMPLOYEE-LINE|before-result') @{Narration='after-result'}
    Wait-ResponseTask $task
    $cell = $model.Current
    Assert ($cell.BeforeSpeech.Drafts[2].Text -eq 'before-result' -and $cell.AfterSpeech.Drafts[2].Text -eq 'after-result') 'Independent narration resume'
    Assert ($cell.Adoption.Dialogue -eq 'EMPLOYEE-LINE' -and $cell.BeforeSpeech.Adopted[0] -eq 'BEFORE-REF' -and $cell.AfterSpeech.Adopted[0] -eq 'AFTER-REF') 'Preserve adoptions'
    $model.NarrationMode = 'after'
    $one = $model.PreviewBatchReferences($true)
    Assert (!$one[0].CanStart -and $one.Count -eq 1) 'Held only'
    $one[0].AllowMissing = $true
    $task = $model.GenerateNarrationReferenceBatchAsync($one)
    $pending = Receive-Prompt @('発言直後') 'AFTER-REF|CUSTOMER-VOICE|見本「'
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    $model.NarrationMode = 'both'
    $cell.BeforeSpeech.Adopted = @('changed')
    $plans = $model.PreviewBatchReferences($true)
    Assert ($plans[0].NeedsConfirmation -and $plans[1].AllowMissing -and !$plans[0].AllowMissing) 'Independent settings and change warning'
    Assert ($model.GenerateNarrationReferenceBatchAsync($plans).IsCompleted -and $model.NarrationStatus -match '再確認') 'Reject unconfirmed group'
    $window = [PromptMatrixStudio.Views.BatchReferenceWindow]::new($plans)
    try {
        Assert (!$window.FindName('StartBatch').IsEnabled) 'Block combined run until reviewed'
        $plans[0].Confirmed = $true
        Assert ($window.FindName('StartBatch').IsEnabled) 'Allow one active plan'
        Assert ($window.FindName('BatchNotice').Text -match '発言前の描写 0案.*発言後の描写 141案') 'Show both planned counts'
    } finally { $window.Close() }
    'Partner and narration reference generation checks passed'
} finally {
    $listener.Close()
}

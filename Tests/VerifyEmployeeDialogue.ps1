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
function Find-ReportList($root,$report) {
    if ($root -is [Windows.Controls.ListBox] -and $root.DataContext -eq $report) { return $root }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($root); $i++) {
        $found = Find-ReportList ([Windows.Media.VisualTreeHelper]::GetChild($root,$i)) $report
        if ($found) { return $found }
    }
}
function Find-FailureButton($root) {
    if ($root -is [Windows.Controls.Button] -and $root.Content -eq '失敗した応答を確認') { return $root }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($root); $i++) {
        $found = Find-FailureButton ([Windows.Media.VisualTreeHelper]::GetChild($root,$i))
        if ($found) { return $found }
    }
}
function Find-TextLabel($root,$label) {
    if ($root -is [Windows.Controls.TextBlock] -and $root.Text -eq $label) { return $true }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($root); $i++) {
        if (Find-TextLabel ([Windows.Media.VisualTreeHelper]::GetChild($root,$i)) $label) { return $true }
    }
    return $false
}
function Test-ReportLink($tab,$report,$index,$summary) {
    $window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
    try {
        $panel = $window.Content
        $window.FindName($tab).IsSelected = $true
        $panel.Measure([Windows.Size]::new(1450,1100))
        $panel.Arrange([Windows.Rect]::new(0,0,1450,1100))
        $panel.UpdateLayout()
        $dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
        Assert (Find-TextLabel $panel $summary) "Live count in $tab"
        $numbers = '候補 1','候補 2','候補 3'
        foreach ($label in ($numbers + @('入力済み','未生成'))) {
            Assert (Find-TextLabel $panel $label) "$tab shows $label"
        }
        $list = Find-ReportList $panel $report
        $button = Find-FailureButton ($list.ItemContainerGenerator.ContainerFromIndex($index))
        $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        $dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
        $selected = $vm.ResponseHistory.Selected
        Assert ($window.FindName('HistoryTab').IsSelected -and $selected.SessionId -eq $report.Rows[$index].SessionId -and $window.FindName('ResponseRaw').Text -ceq $selected.Raw) "$tab opens exact failure"
    } finally { $window.Close() }
}
function Wait-Report($report) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!$report.Rows.Count) {
        $dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::Background)
        Assert ($timer.Elapsed.TotalSeconds -lt 8) 'Retry timeout'
    }
}
function Send-Dialogue($line, $expected) {
    $context = Wait-ResponseTask ($listener.GetContextAsync())
    $body = [IO.StreamReader]::new($context.Request.InputStream).ReadToEnd() | ConvertFrom-Json
    $prompt = $body.messages.content -join ' '
    Assert ($prompt -match 'EmployeeDialogue' -and $prompt -notmatch 'PRIVATE|CustomerDialogue|PlayerDialogue|Narration') 'Prompt fields'
    if ($expected) { Assert ($prompt.Contains($expected)) 'Missing prior dialogue' }
    $content = @{EmployeeDialogue=$line}
    if ($line -eq 'third') { $content.CustomerDialogue='ignored'; $content.Narration='ignored' }
    Send-Content $context $content
}
function Send-PartnerLine($role, $line, $expected) {
    $context = Wait-ResponseTask ($listener.GetContextAsync())
    $body = [IO.StreamReader]::new($context.Request.InputStream).ReadToEnd() | ConvertFrom-Json
    $prompt = $body.messages.content -join ' '
    Assert ($body.model -eq 'mock' -and $prompt.Contains($role) -and $prompt.Contains('PartnerDialogue')) 'Shared model and role'
    Assert ($prompt.Contains($partner.Name) -and $prompt.Contains($partner.Voice) -and $prompt.Contains($partner.Description)) 'Partner profile'
    Assert ($prompt.Contains($vm.Matrix.SelectedCell.Action.Label) -and $prompt.Contains($vm.Matrix.SelectedCell.Reaction.Label)) 'Partner scene'
    Assert ($prompt -notmatch 'EmployeeDialogue|PRIVATE' -and $prompt.Contains($expected)) 'Partner context'
    Send-Content $context @{ PartnerDialogue=$line; EmployeeDialogue='ignore' }
}
function Send-Narration($position, $line, $expected) {
    $context = Wait-ResponseTask ($listener.GetContextAsync())
    $body = [IO.StreamReader]::new($context.Request.InputStream).ReadToEnd() | ConvertFrom-Json
    $prompt = $body.messages.content -join ' '
    Assert ($body.model -eq 'mock' -and $prompt.Contains($position) -and $prompt.Contains('Narration')) 'Narration instruction'
    Assert ($prompt.Contains('profile-test') -and $prompt.Contains($vm.Matrix.SelectedCell.Action.Label) -and $prompt.Contains($vm.Matrix.SelectedCell.Reaction.Label)) 'Narration context'
    Assert ($prompt.Contains($expected) -and $prompt -notmatch 'EmployeeDialogue|PartnerDialogue|batch1') 'Narration isolation'
    if ($line -in 'before2','after3') {
        $wanted,$other = if ($line -eq 'before2') { 'GUIDE-BEFORE','GUIDE-AFTER' } else { 'GUIDE-AFTER','GUIDE-BEFORE' }
        Assert ($prompt.Contains($wanted) -and $prompt -notmatch "EMP-ONLY|$other") 'Independent narration instructions'
    }
    Send-Content $context @{Narration=$line}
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
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = 'Test'
    $vm.SelectedCharacter.PersonalityId = 'bright'
    $vm.SelectedCharacter.PersonalityNote = 'mock-personality-19D'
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
    $broken = '{"EmployeeDialogue": "今日は楽しかったですね。'
    $json = @{choices=@(@{message=@{content=$broken}})} | ConvertTo-Json -Depth 6
    foreach ($payload in $json,'bad envelope') {
        $context = Wait-ResponseTask ($listener.GetContextAsync())
        $request = [IO.StreamReader]::new($context.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        $prompt = $request.messages.content -join ' '
        Assert ($prompt.Contains('性格：明るい') -and $prompt.Contains('mock-personality-19D')) 'Staff personality in mock request'
        $context.Response.Close([Text.Encoding]::UTF8.GetBytes($payload), $false)
    }
    Wait-ResponseTask $task
    $history = $vm.ResponseHistory
    Assert ($history.Items.Count -eq 2 -and $history.Items.GetItemAt(0).Raw -eq 'bad envelope' -and $history.Items.GetItemAt(0).Source -eq 'API応答本文') 'Envelope'
    Assert ($history.Items.GetItemAt(1).Raw -ceq $broken -and $history.Items.GetItemAt(1).Result -eq 'JSON解析失敗' -and $history.Items.GetItemAt(1).Reason) 'Broken JSON'
    Assert ($model.EmployeeReport.Summary -match '成功 0案・失敗 2件' -and $model.EmployeeReport.Rows[0].Description -match '1回目.*JSON解析失敗') 'Show both failures'
    $window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
    try {
        $panel = $window.Content
        $history.FailuresOnly = $true
        foreach ($i in 0,1) {
            $window.FindName('EmployeeTab').IsSelected = $true
            $panel.Measure([Windows.Size]::new(1450,1100))
            $panel.Arrange([Windows.Rect]::new(0,0,1450,1100))
            $panel.UpdateLayout()
            $dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
            $results = Find-ReportList $panel $model.EmployeeReport
            $button = Find-FailureButton ($results.ItemContainerGenerator.ContainerFromIndex($i))
            Assert ($button.DataContext -eq $model.EmployeeReport.Rows[$i]) 'Failure button binding'
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            $panel.UpdateLayout()
            $dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
            Assert ($window.FindName('HistoryTab').IsSelected -and $window.FindName('ResponseRows').SelectedItem -eq $history.Items.GetItemAt(1-$i)) 'Open exact failed record'
            Assert ($window.FindName('ResponseRaw').Text -ceq @($broken,'bad envelope')[$i] -and $history.FailuresOnly) 'Raw response and filter'
        }
    } finally { $window.Close(); $history.FailuresOnly = $false }
    Assert ($model.EmployeeReport.Retry.CanExecute($null)) 'Retry available after parse failure'
    $task = $model.GenerateDraftsAsync()
    Send-Dialogue ' first ' 'first'
    Send-Dialogue ' ' 'first'
    Wait-ResponseTask $task
    Assert ($model.EmployeeReport.Rows[0].Description -match '重複' -and $model.EmployeeReport.Rows[1].Description -match '空欄') 'Separate duplicate and blank'
    Assert (!$cell.TextDrafts[1].EmployeeDialogue -and $cell.TextDrafts.Count -eq 2) 'Duplicate and blank'
    $task = $model.GenerateDraftsAsync()
    Send-Dialogue 'second' 'first'
    Send-Dialogue 'third' 'second'
    Wait-ResponseTask $task
    Assert ($cell.TextDrafts.Count -eq 3 -and $cell.TextDrafts[1].Id -eq $blank.Id -and $cell.TextDrafts[1].Narration -eq 'PRIVATE' -and $cell.TextDrafts[1].ImagePrompt -eq 'tag') 'Fill existing slot'
    Assert ($model.EmployeeReport.Rows[0].Description -match '第2案に追加' -and $model.EmployeeReport.Rows[1].Description -match '第3案に追加' -and !$model.EmployeeReport.Retry.CanExecute($null)) 'Show actual slots and stop retry when full'
    Assert ($history.Items.Count -eq 6 -and $history.Items.GetItemAt(0).Result -eq '候補追加成功' -and $history.Items.GetItemAt(0).Model -eq 'mock') 'History results'
    $window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
    try {
        $rows = $window.FindName('ResponseRows')
        $raw = $window.FindName('ResponseRaw')
        $rows.Parent.Parent.IsSelected = $true
        $dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
        $history.FailuresOnly = $true
        Assert ($rows.Items.Count -eq 4) 'Failure filter'
        $rows.SelectedIndex = 3
        $dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
        Assert ($history.CanDelete -and $raw.IsReadOnly -and $raw.Text -ceq $broken) 'Raw view'
        $raw.Select($broken.IndexOf('今日'), '今日は楽しかったですね。'.Length)
        Assert ($raw.SelectedText -ceq '今日は楽しかったですね。' -and [Windows.Input.ApplicationCommands]::Copy.CanExecute($null,$raw)) 'Partial copy'
        $raw.SelectAll()
        Assert ($raw.SelectedText -ceq $broken) 'Full selection'
        $history.FailuresOnly = $false
    } finally { $window.Close() }
    $draft = $cell.TextDrafts[2]
    foreach ($key in 'CustomerDialogue','PlayerDialogue','PreDialogueNarration','Narration') {
        Assert (!$draft.$key) "Unexpected $key"
        $cell.$key = 'keep'
    }
    $model.UseDraft.Execute($cell.TextDrafts[0])
    Assert ($cell.Dialogues.Text -contains 'first') 'Apply populated legacy draft'
    $model.UseDraft.Execute($draft)
    Assert ($cell.Dialogues.Text -contains 'third') 'Apply dialogue'
    foreach ($key in 'CustomerDialogue','PlayerDialogue','PreDialogueNarration','Narration') { Assert ($cell.$key -eq 'keep') "Lost $key" }
    $task = $model.GenerateBatchAsync()
    $logPath = Join-Path $dir 'llm-responses.jsonl'
    $lock = [IO.File]::Open($logPath, 'Open', 'Read', 'None')
    try {
        Send-Dialogue 'batch1'
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        Assert ($history.Warning -match '保存できません' -and $history.Items.GetItemAt(0).Raw.Contains('batch1')) 'Keep raw on log write failure'
    } finally { $lock.Dispose() }
    Send-Content $pending @{EmployeeDialogue='batch1'}
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    Assert (!$history.Warning -and $history.Items.GetItemAt(0).Failed) 'Retry log save and record duplicate'
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($model.GenerationMessage -match '中断') 'Stop batch'
    Assert ($model.EmployeeReport.Summary -match '一括生成.*成功 1案・失敗 1件・中断 1件' -and $model.EmployeeReport.Rows[0].Description -match '重複' -and $model.EmployeeReport.RetryLabel -match '一括') 'Separate failed batch attempts and cancellations'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    Assert ($model.Current.Adoption.Dialogue -eq 'old' -and $model.Current.TextDrafts[0].IsComplete -and $model.Current.QueuedImageDraftId -eq $blank.Id) 'Reload old data'
    foreach ($key in 'CustomerDialogue','PlayerDialogue','PreDialogueNarration','Narration') {
        Assert ($model.Current.$key -eq 'keep' -and $model.Current.TextDrafts[0].$key -eq 'PRIVATE') "Reload $key"
    }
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
    $history = $vm.ResponseHistory
    Assert ($history.Items.Count -eq 12 -and $history.Items.GetItemAt(0).Result -eq '中断') 'Resumed batch history'
    Assert ($history.Items.GetItemAt(3).Batch -and !$history.Items.GetItemAt(3).Failed -and $history.Items.GetItemAt(3).Result -eq '中断') 'Reload interruption'
    Assert ($history.Items.GetItemAt(4).Batch -and $history.Items.GetItemAt(4).Failed -and $history.Items.GetItemAt(4).Raw.Contains('batch1')) 'Failed attempt before resume'
    Assert ($history.Items.GetItemAt(5).Raw.Contains('batch1') -and $history.Items.GetItemAt(5).ActionId -eq $model.Current.ActionId) 'Reload checkpoint'
    Assert ($history.Items.GetItemAt(11).Raw -ceq $broken -and $history.Items.GetItemAt(11).Failed) 'Previous failure retained'
    $history.FailuresOnly = $true
    Assert ($history.Items.Count -eq 5) 'Exclude interrupted'
    $lock = [IO.File]::Open($logPath, 'Open', 'Read', 'None')
    try {
        $history.Delete($history.Items.GetItemAt(4))
        Assert ($history.Warning -match '削除できません' -and $history.Items.Count -eq 5) 'Failed deletion preserves history'
    } finally { $lock.Dispose() }
    $history.Delete($history.Items.GetItemAt(4))
    $reloaded = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    Assert ($reloaded.ResponseHistory.Items.Count -eq 11 -and $reloaded.ResponseHistory.Items.GetItemAt(10).Raw -eq 'bad envelope') 'Filtered deletion'
    $history.ClearAll()
    $reloaded = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    Assert ($reloaded.ResponseHistory.Items.Count -eq 0) 'Clear hidden records'
    $reloaded.Matrix.SelectedCell = $reloaded.Matrix.Cells[1]
    Assert (($reloaded.InteractionText.Current.TextDrafts.EmployeeDialogue -join ',') -eq 'batch1,batch2,batch3') 'Deletion preserves candidates'
    $history.FailuresOnly = $false
    'Employee dialogue checks passed'

    $vm.SelectedCharacter.Description = 'profile-test'
    $before,$after = $model.NarrationEditors
    $model.Current.TextInstruction = 'EMP-ONLY'
    $before.TextInstruction = 'GUIDE-BEFORE'
    $after.TextInstruction = 'GUIDE-AFTER'
    $before.Drafts[0].Text = 'adopted-before'
    $before.AdoptOne.Execute($before.Drafts[0])
    $before.Drafts[0].Text = 'manual'
    $task = $model.GenerateNarrationAsync($before)
    Send-Narration '発言直前' ' adopted-before ' 'manual'
    Send-Narration '発言直前' 'manual' 'adopted-before'
    Wait-ResponseTask $task
    Assert (!$before.Drafts[1].Text -and !$before.Drafts[2].Text) 'Reject adopted and draft duplicates'
    Assert ($before.Report.Summary -match '失敗 2件' -and $before.Report.Rows[0].Description -match '重複' -and !$after.Report.Rows.Count) 'Independent narration reports'
    Test-ReportLink 'BeforeTab' $before.Report 0 '入力済み 1/3案・残り2案'
    $before.Report.Retry.Execute($null)
    Send-Narration '発言直前' 'before2' 'manual'
    Send-Narration '発言直前' 'before3' 'before2'
    Wait-Report $before.Report
    Assert (!$before.Report.Retry.CanExecute($null) -and $before.DraftSummary -match '3/3案') 'Retry only before speech'
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Kind -eq '地の文') 'Before history'
    Assert (($before.Drafts.Text -join ',') -eq 'manual,before2,before3' -and $before.Adopted[0] -eq 'adopted-before') 'Preserve before adoption'
    Assert (!$model.GenerateNarration.CanExecute($before) -and !$after.Drafts[0].Text) 'Other side untouched'
    $task = $model.GenerateNarrationAsync($after)
    Send-Narration '発言直後' '「quoted」' '交流'
    Send-Narration '発言直後' ' ' '交流'
    Send-Narration '発言直後' 'after3' '交流'
    Wait-ResponseTask $task
    Assert ($after.Report.Rows[0].Description -match '引用符による除外' -and $after.Report.Rows[1].Description -match '空欄' -and $after.Report.Rows[2].Description -match '第3案に追加' -and $before.Report.Summary -match '成功 2案') 'After report retains separate before result'
    Test-ReportLink 'AfterTab' $after.Report 1 '入力済み 1/3案・残り2案'
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Kind -eq '描写文' -and $vm.ResponseHistory.Items.GetItemAt(2).Reason -match '引用符') 'After history'
    Assert (!$after.Drafts[0].Text -and !$after.Drafts[1].Text -and $after.Drafts[2].Text -eq 'after3') 'Exclude quoted and empty responses'
    $task = $model.GenerateNarrationAsync($after)
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $after.Drafts[0].Text = 'manual-during'
    Send-Content $pending @{Narration='late'}
    Send-Narration '発言直後' 'after2' 'manual-during'
    Wait-ResponseTask $task
    Assert (($after.Drafts.Text -join ',') -eq 'manual-during,after2,after3') 'Preserve pending edits'
    $task = $model.RegenerateNarrationAsync($before)
    Send-Narration '発言直前' 'new1' 'manual'
    Send-Narration '発言直前' 'adopted-before' 'new1'
    Send-Narration '発言直前' 'new3' 'new1'
    Wait-ResponseTask $task
    Assert (($before.Drafts.Text -join ',') -eq 'new1,before2,new3' -and !$after.UndoCellRegeneration.CanExecute($null)) 'Replace one side only'
    $before.Report.Retry.Execute($null)
    Send-Narration '発言直前' 'new2' 'new3'
    Wait-Report $before.Report
    Assert (($before.Drafts.Text -join ',') -eq 'new1,new2,new3') 'Retry failed narration slot'
    $before.Drafts[0].Text = 'manual'
    $before.UndoCellRegeneration.Execute($null)
    Assert (($before.Drafts.Text -join ',') -eq 'manual,before2,before3' -and $before.Adopted[0] -eq 'adopted-before' -and $after.Drafts[0].Text -eq 'manual-during') 'Restore one side and preserve adoption'
    $after.Drafts[0].Text = ''
    $task = $model.GenerateNarrationAsync($after)
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    Send-Content $pending @{Narration='late'}
    Wait-ResponseTask $task
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Reason -match '生成対象') 'Changed selection history'
    Assert (!$after.Drafts[0].Text -and !$model.NarrationEditors[1].Drafts[0].Text) 'Ignore late cell response'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    'Narration generation checks passed'

    $partners = $vm.PartnerDialogue
    foreach ($role in 'customer','player') {
        $vm.AddCharacter.Execute($null)
        $partner = $vm.SelectedCharacter
        $partner.Name = "name-$role"
        $partner.Voice = "voice-$role"
        $partner.Description = "description-$role"
        $partner.StudioRole = $role
    }
    $partner = $partners.SelectedPartner
    $row = $partners.Current
    $row.Drafts[0].Text = 'adopted'
    $partners.AdoptOne.Execute($row.Drafts[0])
    $row.Drafts[0].Text = 'manual'
    $task = $partners.GenerateAsync()
    Send-PartnerLine 'お客' ' adopted ' 'manual'
    Send-PartnerLine 'お客' 'manual' 'adopted'
    Wait-ResponseTask $task
    Assert (!$row.Drafts[1].Text -and !$row.Drafts[2].Text) 'Reject duplicate adopted and manual lines'
    Assert ($partners.Report.Summary -match '失敗 2件' -and $partners.Report.Rows[1].Description -match '重複') 'Customer duplicate report'
    Test-ReportLink 'PartnerTab' $partners.Report 1 '入力済み 1/3案・残り2案'
    $partners.Report.Retry.Execute($null)
    Send-PartnerLine 'お客' 'second' 'manual'
    Send-PartnerLine 'お客' 'third' 'second'
    Wait-Report $partners.Report
    Assert ($partners.DraftSummary -match '3/3案' -and !$partners.Report.Retry.CanExecute($null)) 'Retry empty customer lines only'
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Kind -eq 'お客のセリフ') 'Customer history'
    Assert (($row.Drafts.Text -join ',') -eq 'manual,second,third' -and $row.Adopted[0] -eq 'adopted') 'Fill only empty partner slots'
    Assert (!$partners.Generate.CanExecute($null)) 'Full partner cell'
    $task = $partners.RegenerateCellAsync()
    Send-PartnerLine 'お客' 'first-new' 'manual'
    Send-PartnerLine 'お客' 'adopted' 'first-new'
    Send-PartnerLine 'お客' 'third-new' 'first-new'
    Wait-ResponseTask $task
    Assert (($row.Drafts.Text -join ',') -eq 'first-new,second,third-new') 'Keep failed partner slot'
    $partners.Report.Retry.Execute($null)
    Send-PartnerLine 'お客' 'second-new' 'first-new'
    Wait-Report $partners.Report
    Assert (($row.Drafts.Text -join ',') -eq 'first-new,second-new,third-new') 'Retry failed partner slot'
    $row.Drafts[0].Text='manual edit'
    $partners.UndoCellRegeneration.Execute($null)
    Assert (($row.Drafts.Text -join ',') -eq 'manual edit,second,third' -and $row.Adopted[0] -eq 'adopted') 'Undo protects edits and adoption'
    $row.Drafts[0].Text='manual'
    $partner = $partners.Partners[1]
    $partners.SelectedPartner = $partner
    Assert (!$partners.Report.Rows.Count -and !$partners.Report.Retry.CanExecute($null)) 'Hide customer report for player'
    $playerRow = $partners.Current
    $task = $partners.GenerateAsync()
    Send-PartnerLine 'プレイヤー' 'player1' '交流'
    Send-PartnerLine 'プレイヤー' ' ' 'player1'
    Send-PartnerLine 'プレイヤー' 'player1' 'player1'
    Wait-ResponseTask $task
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Kind -eq 'プレイヤーのセリフ' -and $vm.ResponseHistory.Items.GetItemAt(0).Reason -match '重複') 'Player history'
    Assert ($partners.Report.Summary -match '成功 1案・失敗 2件' -and $partners.Report.Rows[1].Description -match '空欄') 'Player result summary'
    Assert ($playerRow.Drafts[0].Text -eq 'player1' -and !$playerRow.Drafts[1].Text -and !$playerRow.Drafts[2].Text) 'Reject blank and repeated player response'
    $task = $partners.GenerateAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $partners.SelectedPartner = $partners.Partners[0]
    Send-Content $pending @{PartnerDialogue='late'}
    Wait-ResponseTask $task
    Assert (!$playerRow.Drafts[1].Text -and $row.Drafts[1].Text -eq 'second') 'Late response after partner switch'
    Assert ($partners.TrySave()) 'Save partner results'
    'Partner generation checks passed'

    # Leave one enabled action, six reactions. The second cell already has three customer lines.
    $interaction = $vm.InteractionList.SelectedInteraction
    foreach ($action in $interaction.Actions) { $action.Enabled = $action.Id -eq $row.ActionId }
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $partner = $partners.SelectedPartner
    Assert ($partners.BatchScope -match '対象 6 セル・残り 15 案') 'Enabled customer scope'
    $partners.Current.TextInstruction = 'batch-guide'
    $task = $partners.GenerateBatchAsync()
    Assert (!$partners.Generate.CanExecute($null) -and $partners.StopGeneration.CanExecute($null)) 'Generation lock'
    Send-PartnerLine 'お客' 'first-auto' 'batch-guide'
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $partners.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($partners.Report.Summary -match '一括生成.*中断 1件' -and $partners.Report.Retry.CanExecute($null)) 'Batch retry after interruption'
    Assert ($partners.Message -match '中断' -and $partners.BatchScope -match '残り 14 案') 'Partner stop'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.InteractionText.TextServer = $url
    $vm.InteractionText.TextModel = 'mock'
    $partners = $vm.PartnerDialogue
    $partner = $partners.SelectedPartner
    Assert ($partners.Current.Drafts[0].Text -eq 'first-auto' -and $partners.BatchScope -match '残り 14 案') 'Partner checkpoint'
    $task = $partners.GenerateBatchAsync()
    Send-PartnerLine 'お客' 'second-auto' 'first-auto'
    Send-PartnerLine 'お客' 'third-auto' 'second-auto'
    foreach ($i in 2..5) {
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$i]
        foreach ($j in 1..3) { Send-PartnerLine 'お客' "cell-$i-$j" '交流' }
    }
    Wait-ResponseTask $task
    Assert ($partners.BatchScope -match '残り 0 案' -and !$partners.GenerateBatch.CanExecute($null)) 'Resume only missing lines'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $partners = $vm.PartnerDialogue
    Assert ($partners.BatchScope -match '残り 0 案') 'Last checkpoint'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    Assert ($partners.Current.Drafts[0].Text -eq 'manual' -and $partners.Current.Adopted[0] -eq 'adopted') 'Preserve manual and adopted'
    $partners.SelectedPartner = $partners.Partners[1]
    Assert ($partners.BatchScope -match '残り 17 案' -and $partners.Current.Drafts[0].Text -eq 'player1') 'Player isolation'
    $vm.InteractionText.TextServer = $url
    $vm.InteractionText.TextModel = 'mock'
    $partner = $partners.SelectedPartner
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $task = $partners.GenerateBatchAsync()
    Send-PartnerLine 'プレイヤー' 'player-auto' '交流'
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $partners.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($partners.BatchScope -match '残り 16 案') 'Player batch'
    $task = $partners.GenerateBatchAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    New-Item -ItemType Directory (Join-Path $dir 'partner-dialogues.json.tmp') | Out-Null
    Send-Content $pending @{PartnerDialogue='unsaved'}
    Wait-ResponseTask $task
    Assert ($partners.Report.Rows[0].Description -match '候補保存失敗' -and $partners.Report.Rows[0].SessionId -eq $vm.ResponseHistory.Items.GetItemAt(0).SessionId) 'Partner rollback report'
    Assert ($partners.Message -match '保存できない' -and !$partners.Current.Drafts[1].Text -and $partners.BatchScope -match '残り 16 案') 'Rollback failed save'
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Result -eq '候補保存失敗' -and $vm.ResponseHistory.Items.GetItemAt(0).Batch) 'Partner rollback history'
    Assert (![IO.File]::ReadAllText($logPath).Contains('profile-test')) 'No prompt in history'
    [IO.File]::AppendAllText($logPath, '{bad')
    $damaged = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    Assert ($damaged.ResponseHistory.Warning -and $damaged.ResponseHistory.Items.Count -gt 0) 'Read intact rows with warning'
    $damaged.ResponseHistory.ClearAll()
    Assert ([IO.File]::ReadAllText($logPath).EndsWith('{bad')) 'Protect damaged history'
    'Partner batch checks passed'
    $path = Join-Path $dir 'narration/characters.json'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Description = 'profile-test'
    $vm.InteractionList.AddInteraction.Execute($null)
    $interaction = $vm.InteractionList.SelectedInteraction
    foreach ($action in $interaction.Actions) { $action.Enabled = $action.Id -eq 'match_partner' }
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    foreach ($cell in $vm.Matrix.Cells) {
        $vm.Matrix.SelectedCell = $cell
        foreach ($editor in $model.NarrationEditors) {
            $editor.Drafts[0].Text = 'adopted'
            $editor.AdoptOne.Execute($editor.Drafts[0])
            $editor.Drafts[0].Text = 'manual'
            $editor.Drafts[1].Text = 'existing'
        }
    }
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    Assert ($model.NarrationScope -match '対象 6 セル・残り 12 案') 'Both scope'
    foreach ($mode in 'before','after') {
        $model.NarrationMode = $mode
        Assert ($model.NarrationScope -match '残り 6 案') 'Single side count'
        $task = $model.GenerateNarrationBatchAsync()
        Assert (!$model.CanSelectNarrationMode -and !$model.GenerateBatch.CanExecute($null)) 'Batch lock'
        $position = if ($mode -eq 'before') { '発言直前' } else { '発言直後' }
        Send-Narration $position "$mode-auto" 'adopted'
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $model.StopGeneration.Execute($null)
        Wait-ResponseTask $task
        $pending.Response.Abort()
        Assert ($model.NarrationBatchReport.Summary -match '一括生成.*中断 1件' -and $model.NarrationBatchReport.Retry.CanExecute($null)) 'Narration batch report'
        $model.NarrationMode = 'both'
        Assert (!$model.NarrationBatchReport.Rows.Count -and !$model.NarrationBatchReport.Retry.CanExecute($null)) 'No stale batch retry'
        $model.NarrationMode = $mode
        Assert ($model.NarrationStatus -match '中断' -and $model.NarrationScope -match '残り 5 案') 'Stop and checkpoint'
    }
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    Assert ($model.NarrationScope -match '残り 10 案' -and $model.Current.BeforeSpeech.Drafts[2].Text -eq 'before-auto' -and $model.Current.AfterSpeech.Drafts[2].Text -eq 'after-auto') 'Reload checkpoints'
    $task = $model.GenerateNarrationBatchAsync()
    foreach ($i in 1..5) {
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$i]
        Send-Narration '発言直前' "before-$i" 'manual'
        Send-Narration '発言直後' "after-$i" 'existing'
    }
    Wait-ResponseTask $task
    Assert ($model.NarrationScope -match '残り 0 案' -and !$model.GenerateNarrationBatch.CanExecute($null)) 'Both complete'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $model = $vm.InteractionText
    Assert ($model.NarrationScope -match '残り 0 案' -and $model.Current.BeforeSpeech.Adopted[0] -eq 'adopted' -and $model.Current.AfterSpeech.Drafts[0].Text -eq 'manual') 'Final save preserves adoptions and edits'
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $model.Current.BeforeSpeech.Drafts[2].Text = ''
    $task = $model.GenerateNarrationBatchAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    New-Item -ItemType Directory (Join-Path $dir 'narration/cell-texts.json.tmp') | Out-Null
    Send-Content $pending @{Narration='unsaved'}
    Wait-ResponseTask $task
    Assert ($model.NarrationBatchReport.Rows[0].Description -match '発言前の描写.*候補保存失敗' -and $model.NarrationBatchReport.Rows[0].SessionId -eq $vm.ResponseHistory.Items.GetItemAt(0).SessionId) 'Narration rollback report'
    Assert ($model.NarrationStatus -match '保存できない' -and $model.NarrationScope -match '残り 1 案') 'Failed save rollback'
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Result -eq '候補保存失敗' -and $vm.ResponseHistory.Items.GetItemAt(0).Raw.Contains('unsaved')) 'Rollback history'
    'Narration batch checks passed'
    $target = $model.Current
    $task = $model.GenerateDraftsAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $vm.SelectedCharacter.StudioRole = 'customer'
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($model.GenerationMessage -match '中断' -and !$target.TextDrafts.Count -and !$model.CanEditEmployee) 'Cancel when employee becomes a partner'
    'Role change checks passed'
    $vm.SelectedCharacter.StudioRole = 'employee'
    $model.DraftSlots[0].EmployeeDialogue = 'manual-one'
    $model.DraftSlots[1].EmployeeDialogue = 'manual-two'
    $kept = $model.Current.TextDrafts[1].Id
    $task = $model.GenerateDraftsAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $pending.Response.Close([Text.Encoding]::UTF8.GetBytes('bad envelope'), $false)
    Wait-ResponseTask $task
    Assert ($model.DraftSummary -match '2/3案・残り1案' -and $model.DraftSlots[2].Status -eq '未生成' -and $model.Current.TextDrafts.Count -eq 2) 'Keep third slot visible after parse failure'
    $model.DraftSlots[2].ImagePrompt = 'tag-before-retry'
    $model.QueueImageDraft.Execute($model.DraftSlots[2].Draft)
    $queued = $model.Current.QueuedImageDraftId
    $model.EmployeeReport.Retry.Execute($null)
    Send-Dialogue 'generated-three' 'manual-two'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($model.StopGeneration.CanExecute($null)) {
        $dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::Background)
        Assert ($timer.Elapsed.TotalSeconds -lt 8) 'Retry timeout'
    }
    Assert ($model.DraftSummary -match '3/3案・残り0案' -and ($model.DraftSlots.EmployeeDialogue -join ',') -eq 'manual-one,manual-two,generated-three') 'Fill one remaining slot'
    Assert ($model.DraftSlots[1].Draft.Id -eq $kept -and $queued -and $model.DraftSlots[2].Draft.Id -eq $queued -and $model.DraftSlots[2].ImagePrompt -eq 'tag-before-retry') 'Preserve IDs and queued tags on retry'
    'Fixed employee slot checks passed'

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
    $vm.PartnerDialogue.SelectedPartner = $vm.Characters[3]
    $vm.PartnerDialogue.Current.Adopted = @('REF-PLAYER')
    Assert ($model.TrySave() -and $vm.PartnerDialogue.TrySave()) 'Save reference sources'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $slots = $model.References
    Assert ($model.ReferenceSummary -match '参考なし') 'No initial references'
    $options = $model.ReferenceOptions($slots[2])
    $picker = [PromptMatrixStudio.Views.ReferenceWindow]::new($slots[2],$options)
    try {
        $picker.FindName('Search').Text = 'お客'
        $list = $picker.FindName('Lines')
        $list.SelectedIndex = 0
        Assert ($list.Items.Count -eq 1 -and $picker.Selection.Source -match '候補 3案目' -and $picker.Selection.Text -eq 'REF-CUSTOMER') 'Filter by speaker and show candidate index'
    } finally { $picker.Close() }
    $labels = 'VOICE','REPLY','CUSTOMER','PLAYER','BEFORE','AFTER'
    $indexes = 0,1,2,2,3,4
    $sources = foreach ($i in 0..5) {
        $model.ReferenceOptions($slots[$indexes[$i]]) | Where-Object Text -eq "REF-$($labels[$i])"
    }
    Assert ($sources.Count -eq 6 -and !$sources[0].SameScene -and $sources[1].Source -match '採用済み' -and $model.ReferenceOptions($slots[0])[0].SameScene) 'Sources, adoption and same scene order'
    foreach ($case in '0','1','2','3','4','5','01','0245','01345') {
        foreach ($slot in $slots) { $slot.Clear.Execute($null) }
        foreach ($i in 0..5) {
            if ($case.Contains("$i")) { Assert ($model.SelectReference($slots[$indexes[$i]],$sources[$i])) "Select $i" }
        }
        $task = $model.GenerateDraftsAsync()
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        $prompt = $body.messages.content -join ' '
        Assert ($prompt -notmatch 'PRIVATE|Person-[234]' -and $prompt -match 'EmployeeDialogue') "Exclude unselected drafts and speaker names $case"
        foreach ($i in 0..5) {
            Assert ($prompt.Contains("REF-$($labels[$i])") -eq $case.Contains("$i")) "Reference scope $case / $i"
        }
        Send-Content $pending @{EmployeeDialogue='generated'; Narration='ignore'}
        Wait-ResponseTask $task
        Assert ($model.Current.TextDrafts[2].EmployeeDialogue -eq 'generated' -and !$model.Current.TextDrafts[2].Narration) 'Only employee line generated'
        $model.Current.TextDrafts.RemoveAt(2)
    }
    foreach ($i in 0..5) {
        Assert ($model.ReferenceOptions($slots[$indexes[$i]]).Contains($sources[$i])) "Reference unchanged $i"
    }
    $task = $model.GenerateBatchAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
    Assert ($body.messages[1].content -notmatch 'REF-' -and $body.messages[1].content -match 'PRIVATE1') 'Batch ignores selected references'
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    $model.Current.AfterSpeech.Drafts[1].Text = 'changed'
    Assert ($model.GenerateDraftsAsync().IsCompleted -and $model.GenerationMessage -match '選び直す') 'Reject stale selection'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    Assert ($model.ReferenceSummary -match '参考なし') 'Reset on target change'
    'Employee reference checks passed'

    foreach ($personIndex in 2,3) {
        $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
        $vm.InteractionText.TextServer = $url
        $vm.InteractionText.TextModel = 'mock'
        $model = $vm.PartnerDialogue
        $model.SelectedPartner = $vm.Characters[$personIndex]
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
        $row = $model.Current
        $row.TextInstruction = "guide-$personIndex"
        $row.Drafts[0].Text = 'PRIVATE-A'
        $row.Drafts[1].Text = 'PRIVATE-B'
        if ($personIndex -eq 2) {
            $role = 'お客'
            $labels = 'CUSTOMER','PLAYER','REPLY','BEFORE','AFTER'
            $row.Drafts[2].Text = ''
            $row.Adopted = @('REF-CUSTOMER')
        } else {
            $role = 'プレイヤー'
            $labels = 'PLAYER','CUSTOMER','REPLY','BEFORE','AFTER'
        }
        $slots = $model.References
        Assert ($model.ReferenceSummary -match '参考なし') 'Partner starts without references'
        $sources = foreach ($i in 0..4) {
            $model.ReferenceOptions($slots[$i]) | Where-Object Text -eq "REF-$($labels[$i])"
        }
        Assert ($sources.Count -eq 5 -and $sources[0].PersonId -eq $row.PartnerId -and $sources[1].PersonId -ne $row.PartnerId) 'Separate own and other speakers'
        Assert (!$model.SelectReference($slots[1],$sources[0])) 'Prevent own line as other speaker'
        foreach ($case in '0','1','2','3','4','01','0234','01234','duplicate') {
            foreach ($slot in $slots) { $slot.Clear.Execute($null) }
            $scope = if ($case -eq 'duplicate') { '2' } else { $case }
            foreach ($i in 0..4) {
                if ($scope.Contains("$i")) { Assert ($model.SelectReference($slots[$i],$sources[$i])) "Partner select $i" }
            }
            $task = $model.GenerateAsync()
            $pending = Wait-ResponseTask ($listener.GetContextAsync())
            $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
            $prompt = $body.messages.content -join ' '
            Assert ($prompt.Contains("guide-$personIndex")) "Partner instruction $case"
            Assert ($prompt.Contains($role) -and $prompt.Contains('PartnerDialogue') -and $prompt.Contains('先取り') -and $prompt -notmatch 'PRIVATE|Person-[12]') "Partner prompt $case"
            foreach ($i in 0..4) {
                Assert ($prompt.Contains("REF-$($labels[$i])") -eq $scope.Contains("$i")) "Partner reference scope $case / $i"
            }
            $reply = if ($case -eq 'duplicate') { 'PRIVATE-A' } else { 'generated-partner' }
            Send-Content $pending @{PartnerDialogue=$reply; EmployeeDialogue='ignore'}
            Wait-ResponseTask $task
            if ($case -eq 'duplicate') {
                Assert (!$row.Drafts[2].Text) 'Keep local duplicate detection'
            } else {
                Assert ($row.Drafts[2].Text -eq 'generated-partner') 'Fill only target partner'
                $row.Drafts[2].Text = ''
            }
        }
        foreach ($i in 0..4) {
            Assert ($model.ReferenceOptions($slots[$i]).Contains($sources[$i])) "Partner source preserved $i"
        }
        $task = $model.GenerateBatchAsync()
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        Assert ($body.messages[1].content -notmatch 'REF-REPLY' -and $body.messages[1].content -match 'PRIVATE-A') 'Partner batch keeps original prompt'
        $model.StopGeneration.Execute($null)
        Wait-ResponseTask $task
        $pending.Response.Abort()
        $slots[2].Clear.Execute($null)
        Assert ($model.SelectReference($slots[0],$sources[0])) 'Select own adoption'
        $row.Adopted = @('changed')
        Assert ($model.GenerateAsync().IsCompleted -and $model.Message -match '選び直す') 'Stale partner adoption blocked'
        $row.Adopted = @($sources[0].Text)
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
        Assert ($model.ReferenceSummary -match '参考なし') 'Reset when scene changes'
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
        Assert ($model.SelectReference($slots[2],$sources[2])) 'Reselect employee reply'
        $model.SelectedPartner = $vm.Characters[5-$personIndex]
        Assert ($model.ReferenceSummary -match '参考なし') 'Reset when partner changes'
        $model.SelectedPartner = $vm.Characters[$personIndex]
        Assert ($model.SelectReference($slots[2],$sources[2])) 'Select before saving'
        $task = $model.GenerateAsync()
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        Send-Content $pending @{PartnerDialogue='saved-generated'}
        Wait-ResponseTask $task
        Assert ($model.TrySave()) 'Save generated partner dialogue'
        $loaded = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
        $loaded.PartnerDialogue.SelectedPartner = $loaded.Characters[$personIndex]
        Assert ($loaded.PartnerDialogue.Current.Drafts[2].Text -eq 'saved-generated' -and $loaded.PartnerDialogue.Current.Adopted[0] -eq $sources[0].Text -and $loaded.PartnerDialogue.ReferenceSummary -match '参考なし') 'Restore generation and adoption without reference selection'
        Assert ($loaded.PartnerDialogue.ReferenceOptions($loaded.PartnerDialogue.References[2]).Contains($sources[2])) 'Reload employee reference intact'
    }
    'Partner reference checks passed'

    $path = Join-Path $dir 'outcomes/characters.json'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = 'Results'
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = 'Results'
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $task = $model.GenerateDraftsAsync()
    Send-Content (Wait-ResponseTask ($listener.GetContextAsync())) @{WrongKey='missing'}
    Send-Dialogue 'only-line'
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $pending.Response.StatusCode = 503
    $pending.Response.Close([Text.Encoding]::UTF8.GetBytes('unavailable'), $false)
    Wait-ResponseTask $task
    Assert ($model.EmployeeReport.Summary -match '成功 1案・失敗 2件' -and $model.EmployeeReport.Rows[0].Description -match '必要項目なし' -and $model.EmployeeReport.Rows[1].Description -match '2回目.*第1案に追加' -and $model.EmployeeReport.Rows[2].Description -match '通信失敗') 'Separate missing field, actual slot and HTTP failure'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    Assert (!$model.EmployeeReport.Rows.Count -and !$model.EmployeeReport.Retry.CanExecute($null)) 'No stale retry on other cells'
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $task = $model.GenerateBatchAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    New-Item -ItemType Directory (Join-Path $dir 'outcomes/cell-texts.json.tmp') | Out-Null
    Send-Content $pending @{EmployeeDialogue='cannot-save'}
    Wait-ResponseTask $task
    Assert ($model.EmployeeReport.Summary -match '成功 0案・失敗 1件' -and $model.EmployeeReport.Rows[0].Description -match '候補保存失敗' -and $model.Current.TextDrafts.Count -eq 1) 'Report save failure after rollback'
    Assert ($model.EmployeeReport.Rows[0].SessionId -eq $vm.ResponseHistory.Items.GetItemAt(0).SessionId) 'Link batch failure to original response'
    'Employee generation result checks passed'

    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = 'Test Customer'
    $vm.SelectedCharacter.StudioRole = 'customer'
    $vm.SelectedCharacter = $vm.Characters[0]
    $partners = $vm.PartnerDialogue
    $before = $model.NarrationEditors[0]
    foreach ($kind in 'partner','before') {
        if ($kind -eq 'partner') {
            $report = $partners.Report
            $task = $partners.GenerateAsync()
        } else {
            $report = $before.Report
            $task = $model.GenerateNarrationAsync($before)
        }
        Send-Content (Wait-ResponseTask ($listener.GetContextAsync())) @{WrongKey='missing'}
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $pending.Response.Close([Text.Encoding]::UTF8.GetBytes('bad envelope'), $false)
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $pending.Response.StatusCode = 503
        $pending.Response.Close([Text.Encoding]::UTF8.GetBytes('unavailable'), $false)
        Wait-ResponseTask $task
        Assert ($report.Summary -match '失敗 3件' -and $report.Rows[0].Description -match '必要項目なし' -and $report.Rows[1].Description -match 'JSON解析失敗' -and $report.Rows[2].Description -match '通信失敗') "Failure categories for $kind"
    }
    'Shared generation report checks passed'

    $path = Join-Path $dir 'narration-references/characters.json'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    foreach ($role in 'employee','employee','customer','player') {
        $vm.AddCharacter.Execute($null)
        $vm.SelectedCharacter.Name = "Narrator-$($vm.Characters.Count)"
        $vm.SelectedCharacter.StudioRole = $role
    }
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = 'Reference test'
    $model = $vm.InteractionText
    $vm.SelectedCharacter = $vm.Characters[1]
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
    $model.Current.BeforeSpeech.Drafts[1].Text = 'STYLE-B'
    $model.Current.AfterSpeech.Adopted = @('STYLE-A')
    $model.Current.Dialogues[0].Text = 'PRIVATE-OTHER'
    $vm.SelectedCharacter = $vm.Characters[0]
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
    $model.Current.BeforeSpeech.Adopted = @('SCENE-B')
    $model.Current.AfterSpeech.Adopted = @('SCENE-A')
    $model.Current.Dialogues[0].Text = 'SCENE-EMP'
    $model.Current.Narration = 'PRIVATE-LEGACY'
    foreach ($editor in $model.NarrationEditors) {
        $editor.Drafts[0].Text = 'PRIVATE-1'
        $editor.Drafts[1].Text = 'PRIVATE-2'
    }
    $vm.PartnerDialogue.SelectedPartner = $vm.Characters[2]
    $vm.PartnerDialogue.Current.Drafts[0].Text = 'SCENE-CUSTOMER'
    $vm.PartnerDialogue.SelectedPartner = $vm.Characters[3]
    $vm.PartnerDialogue.Current.Adopted = @('SCENE-PLAYER')
    Assert ($model.TrySave() -and $vm.PartnerDialogue.TrySave()) 'Save narration reference fixture'
    foreach ($side in 0,1) {
        $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
        $model = $vm.InteractionText
        $model.TextServer = $url
        $model.TextModel = 'mock'
        $editor = $model.NarrationEditors[$side]
        $opposite = $model.NarrationEditors[1-$side]
        $target = @('発言直前の地の文','発言直後の描写文')[$side]
        $otherText = @('SCENE-A','SCENE-B')[$side]
        $slots = $editor.References
        Assert ($editor.ReferenceSummary -match '参考なし' -and $slots.Count -eq 5) 'No saved reference state'
        $labels = 'STYLE-B','STYLE-A','SCENE-EMP','SCENE-CUSTOMER','SCENE-PLAYER',$otherText
        $indexes = 0,1,2,3,3,4
        $sources = foreach ($i in 0..5) {
            $editor.ReferenceOptions($slots[$indexes[$i]]) | Where-Object Text -eq $labels[$i]
        }
        Assert ($sources.Count -eq 6 -and !$sources[0].SameScene -and $sources[5].SameScene -and $editor.ReferenceOptions($slots[0])[0].SameScene) 'Style and scene sources sorted'
        Assert ($editor.ReferenceOptions($slots[2]).Count -eq 1 -and $editor.ReferenceOptions($slots[4]).Text -notcontains 'PRIVATE-LEGACY') 'Only target employee and independent narration'
        foreach ($case in '0','1','2','3','4','5','0235','01245') {
            foreach ($slot in $slots) { $slot.Clear.Execute($null) }
            foreach ($i in 0..5) {
                if ($case.Contains("$i")) { Assert ($editor.SelectReference($slots[$indexes[$i]],$sources[$i])) "Select $side / $i" }
            }
            $task = $model.GenerateNarrationAsync($editor)
            $pending = Wait-ResponseTask ($listener.GetContextAsync())
            $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
            $prompt = $body.messages.content -join ' '
            Assert ($prompt.Contains($target) -and $prompt.Contains('Narration') -and $prompt -notmatch 'PRIVATE|Narrator-[234]|EmployeeDialogue|PartnerDialogue|セリフのみです') "Narration prompt $side / $case"
            foreach ($i in 0..5) {
                Assert ($prompt.Contains($labels[$i]) -eq $case.Contains("$i")) "Include only selected source $i / $case"
            }
            Send-Content $pending @{Narration='new text'; EmployeeDialogue='ignored'}
            Wait-ResponseTask $task
            Assert ($editor.Drafts[2].Text -eq 'new text' -and !$opposite.Drafts[2].Text -and $opposite.ReferenceSummary -match '参考なし') 'Independent target'
            $editor.Drafts[2].Text = ''
        }
        $task = $model.GenerateNarrationAsync($editor)
        Send-Content (Wait-ResponseTask ($listener.GetContextAsync())) @{Narration='PRIVATE-1'}
        Wait-ResponseTask $task
        Assert ($editor.Report.Rows[0].Description -match '重複' -and !$editor.Drafts[2].Text) 'Local duplicate check'
        $model.Current.Dialogues[0].Text = 'changed'
        Assert ($model.GenerateNarrationAsync($editor).IsCompleted -and $editor.Message -match '選び直す') 'Reject stale reference'
        $model.Current.Dialogues[0].Text = 'SCENE-EMP'
        $editor.Report.Retry.Execute($null)
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        Assert ($body.messages[1].content.Contains($otherText) -and $body.messages[1].content.Contains('SCENE-PLAYER')) 'Retry includes references'
        Send-Content $pending @{Narration='retry result'}
        Wait-Report $editor.Report
        Assert ($editor.Drafts[2].Text -eq 'retry result' -and $model.TrySave()) 'Save generated narration'
        $loaded = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
        $loadedEditor = $loaded.InteractionText.NarrationEditors[$side]
        Assert ($loadedEditor.Drafts[2].Text -eq 'retry result' -and $loadedEditor.ReferenceSummary -match '参考なし') 'Reload without selection'
        foreach ($i in 0..5) {
            Assert ($loadedEditor.ReferenceOptions($loadedEditor.References[$indexes[$i]]).Contains($sources[$i])) "Reference preserved $i"
        }
        $editor.Drafts[2].Text = ''
        $model.NarrationMode = @('before','after')[$side]
        $task = $model.GenerateNarrationBatchAsync()
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        Assert ($body.messages[1].content -match 'PRIVATE-1' -and $body.messages[1].content -notmatch 'STYLE-|SCENE-EMP|SCENE-PLAYER|参考文') 'Batch ignores single-cell reference choices'
        $model.StopGeneration.Execute($null)
        Wait-ResponseTask $task
        $pending.Response.Abort()
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[1]
        Assert (!$editor.ReferenceOptions($slots[0]).Count -and $model.NarrationEditors[$side].ReferenceSummary -match '参考なし') 'Reset on cell switch'
    }
    'Narration reference checks passed'

    function Send-RawMessage($content) {
        $context = Wait-ResponseTask ($listener.GetContextAsync())
        $envelope = @{choices=@(@{message=@{content=$content}})} | ConvertTo-Json -Depth 5
        $context.Response.Close([Text.Encoding]::UTF8.GetBytes($envelope), $false)
    }
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $dir 'markdown/characters.json'))
    foreach ($role in 'employee','customer') {
        $vm.AddCharacter.Execute($null)
        $vm.SelectedCharacter.Name = $role
        $vm.SelectedCharacter.StudioRole = $role
    }
    $vm.SelectedCharacter = $vm.Characters[0]
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = 'Markdown'
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $fence = '```'
    $json = '{"EmployeeDialogue":"ありがとうございます。"}'
    $wrapped = "  ${fence}json`r`n$json`r`n$fence  "
    $task = $model.GenerateDraftsAsync()
    Send-RawMessage $wrapped
    Send-RawMessage ('```JSON {"EmployeeDialogue":"inline"} ```')
    Send-RawMessage ('```{"EmployeeDialogue":"inside ``` text"}```')
    Wait-ResponseTask $task
    Assert (($model.Current.TextDrafts.EmployeeDialogue -join ',') -ceq 'ありがとうございます。,inline,inside ``` text') 'Parse JSON fences without changing text'
    Assert ($vm.ResponseHistory.Items.GetItemAt(2).Raw -ceq $wrapped) 'Keep untouched Markdown in history'
    $model.ClearDrafts.Execute($null)
    $task = $model.GenerateDraftsAsync()
    Send-RawMessage ("intro $wrapped")
    Send-RawMessage ("$wrapped`n$wrapped")
    Send-RawMessage ("${fence}json`n{bad}`n$fence")
    Wait-ResponseTask $task
    Assert ($model.EmployeeReport.Summary -match '失敗 3件' -and $model.EmployeeReport.Rows[2].Description -match '行 2' -and $model.DraftSummary -match '0/3案') 'Reject prose, multiple blocks and invalid JSON with original line numbers'
    $task = $vm.PartnerDialogue.GenerateAsync()
    Send-RawMessage '```json {"PartnerDialogue":"hello"} ```'
    Send-RawMessage '```json {"PartnerDialogue":"hello"} ```'
    Send-RawMessage '```json {"EmployeeDialogue":"wrong"} ```'
    Wait-ResponseTask $task
    Assert ($vm.PartnerDialogue.Current.Drafts[0].Text -eq 'hello' -and $vm.PartnerDialogue.Report.Rows[1].Description -match '重複' -and $vm.PartnerDialogue.Report.Rows[2].Description -match '必要項目なし') 'Keep partner field and duplicate checks'
    $task = $model.GenerateNarrationBatchAsync()
    Send-RawMessage '```json {"Narration":"うなずいた。"} ```'
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($model.Current.BeforeSpeech.Drafts[0].Text -eq 'うなずいた。') 'Accept fenced narration in batch'
    'Markdown JSON checks passed'

    $entry = $vm.ResponseHistory.Items.GetItemAt(0)
    Assert ($entry.Result -eq '中断' -and !$entry.Failed -and $entry.TimeoutSeconds -eq 120) 'Manual stop is not a timeout'
    $settings = $vm.Settings
    foreach ($bad in '0','86401','abc','1.5') {
        $settings.TimeoutInput = $bad
        $settings.SaveTimeout.Execute($null)
        Assert ($settings.TimeoutSeconds -eq 120) 'Reject invalid timeout'
    }
    $settings.TimeoutInput = '1'
    $settings.SaveTimeout.Execute($null)
    $model.TextServer = $url + 'secret-path/'
    $model.TextModel = 'mock'
    $task = $model.GenerateDraftsAsync()
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $settings.TimeoutInput = '300'
    $settings.SaveTimeout.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    $entry = $vm.ResponseHistory.Items.GetItemAt(0)
    Assert ($entry.Failed -and $entry.TimeoutSeconds -eq 1 -and $entry.ElapsedMilliseconds -ge 900 -and $entry.Reason -match 'タイムアウト') 'Timeout uses snapshot'
    Assert ($entry.Details -notmatch 'secret-path' -and $entry.Details -match '127.0.0.1' -and $model.EmployeeReport.Rows[0].Description -match 'タイムアウト') 'Safe timeout diagnostics'
    foreach ($code in 400,404,500,503) {
        $task = $model.GenerateDraftsAsync()
        $pending = Wait-ResponseTask ($listener.GetContextAsync())
        $pending.Response.StatusCode = $code
        $pending.Response.StatusDescription = 'private-phrase'
        $body = if ($code -eq 500) { '' } else { 'private-body' }
        $pending.Response.Close([Text.Encoding]::UTF8.GetBytes($body),$false)
        Wait-ResponseTask $task
        $entry = $vm.ResponseHistory.Items.GetItemAt(0)
        Assert ($entry.HttpStatus -eq $code -and $entry.Raw -ceq $body -and $entry.TimeoutSeconds -eq 300 -and $entry.Reason -match "HTTP $code") "HTTP $code"
        Assert ($entry.Details -match 'HttpRequestException' -and $entry.Details -notmatch 'private|secret-path|EmployeeDialogue') 'Exclude server text and prompt from copy'
    }
    $reload = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $dir 'markdown/characters.json'))
    Assert ($reload.Settings.TimeoutInput -eq '300' -and $reload.ResponseHistory.Items.GetItemAt(0).Details -ceq $entry.Details) 'Reload timeout and diagnostics'
    $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $probe.Start()
    $model.TextServer = "http://127.0.0.1:$($probe.LocalEndpoint.Port)/"
    $probe.Stop()
    $model.TextModel = 'mock'
    Wait-ResponseTask ($model.GenerateDraftsAsync())
    Assert ($vm.ResponseHistory.Items.GetItemAt(0).Reason -match '接続拒否') 'Connection refused'
    $old = New-Item -ItemType Directory (Join-Path $dir 'old-history')
    Set-Content (Join-Path $old 'settings.json') '{"Theme":"Dark"}'
    Set-Content (Join-Path $old 'llm-responses.jsonl') '{"Result":"通信失敗","Failed":true,"Raw":"original"}'
    $legacy = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $old 'characters.json'))
    Assert ($legacy.Settings.SelectedTheme -eq 'Dark' -and $legacy.Settings.TimeoutSeconds -eq 120) 'Legacy settings'
    $entry = $legacy.ResponseHistory.Items.GetItemAt(0)
    Assert ($entry.Details -match '上限 未記録' -and $entry.Raw -eq 'original') 'Legacy history'
    'Communication checks passed'

    $path = Join-Path $dir 'reference-batch/characters.json'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    foreach ($role in 'employee','employee','customer') {
        $vm.AddCharacter.Execute($null)
        $vm.SelectedCharacter.Name = "Person-$($vm.Characters.Count)"
        $vm.SelectedCharacter.StudioRole = $role
    }
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = 'ref-batch'
    $vm.SelectedCharacter = $vm.Characters[1]
    $model = $vm.InteractionText
    $source = $model.Current
    $source.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
        CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='REF-REPLY'; Narration='PRIVATE'
    }
    $vm.SelectedCharacter = $vm.Characters[0]
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $model.Current.Dialogues[0].Text = 'REF-VOICE'
    $model.Current.BeforeSpeech.Adopted = @('REF-BEFORE')
    $model.Current.AfterSpeech.Adopted = @('REF-AFTER')
    $model.DraftSlots[0].EmployeeDialogue = 'PRIVATE'
    $model.Current.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
        CandidateId=[guid]::NewGuid().ToString('N'); Dialogue='KEEP'
    }
    $vm.PartnerDialogue.SelectedPartner = $vm.Characters[2]
    $vm.PartnerDialogue.Current.Adopted = @('REF-CUSTOMER')
    Assert ($vm.PartnerDialogue.TrySave()) 'Save partner'
    $preview = $model.PreviewBatchReferences($false)[0]
    $preview.Slots[0].Selected = $preview.Slots[0].Options | Where-Object Label -match 'REF-VOICE'
    foreach ($i in 1..4) { $preview.Slots[$i].Selected = $preview.Slots[$i].Options[1] }
    Assert ($preview.CanStart -and $preview.Summary -match '1セル・2案') 'Hold all but one cell'
    $source.Adoption.Dialogue = 'edited'
    Assert ($model.GenerateReferenceBatchAsync($preview).IsCompleted -and $model.GenerationMessage -match '再確認') 'Reject stale source'
    $source.Adoption.Dialogue = 'REF-REPLY'
    function Send-ReferenceReply($line) {
        $context = Wait-ResponseTask ($listener.GetContextAsync())
        $body = [IO.StreamReader]::new($context.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        $prompt = $body.messages.content -join ' '
        foreach ($marker in 'REF-VOICE','REF-REPLY','REF-CUSTOMER','REF-BEFORE','REF-AFTER') {
            Assert ($prompt.Contains($marker)) "Missing $marker"
        }
        Assert ($prompt -notmatch 'PRIVATE|KEEP|batch-one' -and $prompt -match 'EmployeeDialogue') 'Only selected references'
        Send-Content $context @{EmployeeDialogue=$line}
    }
    $task = $model.GenerateReferenceBatchAsync($preview)
    Send-ReferenceReply 'batch-one'
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    Assert ($model.EmployeeReport.RetryLabel -match '再確認' -and $model.GenerationMessage -match '保留 47') 'Review before retry'
    $vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
    $vm.SelectedCharacter = $vm.Characters[0]
    $model = $vm.InteractionText
    $model.TextServer = $url
    $model.TextModel = 'mock'
    $preview = $model.PreviewBatchReferences($false)[0]
    Assert ($preview.CanStart -and $preview.Summary -match '1セル・1案') "Restore choices $($preview.Warning) $($preview.Summary)"
    $task = $model.GenerateReferenceBatchAsync($preview)
    Send-ReferenceReply 'PRIVATE'
    Wait-ResponseTask $task
    Assert ($model.EmployeeReport.Rows[0].Description -match '重複') 'Local duplicate rejection'
    $task = $model.GenerateReferenceBatchAsync($preview)
    Send-ReferenceReply 'batch-two'
    Wait-ResponseTask $task
    Assert (($model.Current.TextDrafts.EmployeeDialogue -join ',') -eq 'PRIVATE,batch-one,batch-two' -and $model.Current.Adoption.Dialogue -eq 'KEEP') 'Fill only missing employee slots'
    $preview = $model.PreviewBatchReferences($false)[0]
    Assert (!$preview.CanStart -and $preview.Summary -match '保留 47') 'All remaining cells held'
    $preview.AllowMissing = $true
    $task = $model.GenerateReferenceBatchAsync($preview)
    $pending = Wait-ResponseTask ($listener.GetContextAsync())
    $body = [IO.StreamReader]::new($pending.Request.InputStream).ReadToEnd() | ConvertFrom-Json
    Assert (($body.messages.content -join ' ') -notmatch 'REF-(VOICE|REPLY|BEFORE|AFTER|CUSTOMER)|見本「') 'Fallback drops every reference'
    $model.StopGeneration.Execute($null)
    Wait-ResponseTask $task
    $pending.Response.Abort()
    $model.Current.Dialogues[0].Text = 'new voice'
    $preview = $model.PreviewBatchReferences($false)[0]
    Assert ($preview.NeedsConfirmation -and !$preview.CanStart -and $preview.AllowMissing) 'Require review after change'
    $preview.Confirmed = $true
    Assert ($preview.CanStart) 'Explicit review enables generation'
    $file = Get-ChildItem (Join-Path $dir 'reference-batch/employee-batch-references') -Filter '*.json'
    Assert ((Get-Content $file.FullName -Raw) -notmatch 'REF-|PRIVATE') 'Settings omit source text'
    Set-Content $file.FullName 'broken'
    $preview = $model.PreviewBatchReferences($false)[0]
    Assert (!$preview.CanStart -and $preview.Warning -match '読み込めません') 'Protect damaged settings'
    $vm.SelectedCharacter = $vm.Characters[1]
    Assert ($model.PreviewBatchReferences($false)[0].CanStart) 'Settings isolated by employee'
    $vm.InteractionList.AddInteraction.Execute($null)
    $vm.InteractionList.SelectedInteraction.Name = 'second interaction'
    foreach ($index in 0,2) {
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$index]
        $model.Current.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
            CandidateId=[guid]::NewGuid().ToString('N'); Dialogue="cell-source-$index"
        }
    }
    $vm.SelectedCharacter = $vm.Characters[0]
    foreach ($index in 0,2) {
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$index]
        $model.DraftSlots[0].EmployeeDialogue = 'keep-0'
        $model.DraftSlots[1].EmployeeDialogue = 'keep-1'
    }
    $preview = $model.PreviewBatchReferences($false)[0]
    $preview.Slots[1].Selected = $preview.Slots[1].Options | Where-Object Label -match 'second interaction'
    Assert ($preview.CanStart -and $preview.Summary -match '2セル・2案') 'Settings isolated by interaction'
    $task = $model.GenerateReferenceBatchAsync($preview)
    foreach ($index in 0,2) {
        $context = Wait-ResponseTask ($listener.GetContextAsync())
        $body = [IO.StreamReader]::new($context.Request.InputStream).ReadToEnd() | ConvertFrom-Json
        $prompt = $body.messages.content -join ' '
        Assert ($prompt.Contains("cell-source-$index") -and !$prompt.Contains("cell-source-$(2-$index)") -and $prompt -notmatch 'keep-') 'No cross-cell reference leak'
        Send-Content $context @{EmployeeDialogue="result-$index"}
    }
    Wait-ResponseTask $task
    foreach ($index in 0,1,2) {
        $vm.Matrix.SelectedCell = $vm.Matrix.Cells[$index]
        if ($index -eq 1) { Assert (!$model.Current.TextDrafts.Count) 'Held cell unchanged' }
        else { Assert ($model.DraftSlots[2].EmployeeDialogue -eq "result-$index") 'Correct cell and slot' }
    }
    'Employee reference batch generation checks passed'
} finally {
    $listener.Close()
}

param([string]$UnityPath,[switch]$SkipBuild,[switch]$PlaytestMaterials)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$project=Join-Path $repo 'UnityGame'
$version=((Get-Content (Join-Path $project 'ProjectSettings/ProjectVersion.txt')|Where-Object {$_ -match '^m_EditorVersion:'}) -split ':',2)[1].Trim()
if(-not $UnityPath){
 $UnityPath=Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Unity.exe"
 if(-not (Test-Path -LiteralPath $UnityPath)){
  $hubPath=Join-Path $env:APPDATA 'UnityHub/editors-v2.json'
  if(Test-Path -LiteralPath $hubPath){$editor=@((Get-Content $hubPath -Raw|ConvertFrom-Json).data|Where-Object {$_.version -eq $version})|Select-Object -First 1;if($editor){$UnityPath=@($editor.location)[0]}}
 }
}
if(-not (Test-Path -LiteralPath $UnityPath)){throw "Unity $version not found"}
$lockPath=Join-Path $project 'Temp/UnityLockfile'
if(Test-Path -LiteralPath $lockPath){
 # A package-resolution failure can leave an empty generated lock after Unity exits.
 if(Get-Process Unity -ErrorAction SilentlyContinue){throw 'Close the UnityGame Editor before batch verification.'}
 $lockInfo=Get-Item -LiteralPath $lockPath -Force
 $tempInfo=Get-Item -LiteralPath (Split-Path $lockPath -Parent) -Force
 if(($lockInfo.Attributes -band [IO.FileAttributes]::ReparsePoint) -or ($tempInfo.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unity lock path contains a link'}
 $handle=[IO.File]::Open($lockPath,'Open','ReadWrite','Delete')
 try{if($handle.Length -ne 0){throw 'Unexpected Unity lock contents; kept it unchanged'};[IO.File]::Delete($lockPath)}finally{$handle.Dispose()}
}
$run=Join-Path $repo ('TestResults/UnityVerification-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $run | Out-Null
& pwsh -NoProfile -Sta -File (Join-Path $PSScriptRoot 'PrepareUnityFixture.ps1') -RunDirectory $run
if($LASTEXITCODE -ne 0){throw 'WPF fixture verification failed'}
$manifest=Join-Path $run 'moved-package/manifest.json';$oracle=Join-Path $run 'wpf-oracle.json'
$normalRoot=Join-Path $run 'normal'
$readerScript=Join-Path $PSScriptRoot 'VerifyPackageReaders.ps1'
if($PlaytestMaterials){
 & pwsh -NoProfile -Sta -File $readerScript -RunDirectory $normalRoot -FixtureOnly -PlaytestMaterials
}else{
 & pwsh -NoProfile -Sta -File $readerScript -RunDirectory $normalRoot -FixtureOnly
}
if($LASTEXITCODE -ne 0){throw 'WPF normal demo fixture verification failed'}
$previewRoot=Join-Path $run 'preview'
& pwsh -NoProfile -Sta -File (Join-Path $PSScriptRoot 'VerifyDataExport.ps1') -RunDirectory $previewRoot -WritePreviewOracle | Out-Null
if($LASTEXITCODE -ne 0){throw 'WPF version 3 fixture verification failed'}
$env:PROMPT_MATRIX_NORMAL_ROOT=$normalRoot
$env:PROMPT_MATRIX_PREVIEW_ROOT=$previewRoot
$env:PROMPT_MATRIX_MANIFEST=$manifest;$env:PROMPT_MATRIX_ORACLE=$oracle;$env:PROMPT_MATRIX_REPORT=Join-Path $run 'unity-editor-report.json'
function Run-Process([string]$Executable,[string[]]$Arguments,[int]$TimeoutSeconds=600){
 $process=Start-Process -FilePath $Executable -ArgumentList $Arguments -WindowStyle Hidden -PassThru
 if(-not $process.WaitForExit($TimeoutSeconds*1000)){Stop-Process -Id $process.Id;throw "Process timed out. Logs: $run"}
 if($process.ExitCode -ne 0){throw "Process failed ($($process.ExitCode)). Logs: $run"}
}
try{
 Run-Process $UnityPath @('-batchmode','-quit','-projectPath',('"'+$project+'"'),'-executeMethod','PromptMatrixGame.Editor.ProjectSetup.Verify','-logFile',('"'+(Join-Path $run 'editor.log')+'"'))
 $editorReport=Get-Content (Join-Path $run 'unity-editor-report.json') -Raw|ConvertFrom-Json
 if(-not $editorReport.allPassed){throw 'Unity Editor verification failed'}
 $normalEditor=Get-Content (Join-Path $run 'unity-normal-editor-report.json') -Raw|ConvertFrom-Json
 if(-not $normalEditor.allPassed){throw 'Unity Editor normal play verification failed'}
 $previewEditor=Get-Content (Join-Path $run 'unity-preview-editor-report.json') -Raw|ConvertFrom-Json
 if(-not $previewEditor.allPassed){throw 'Unity Editor version 3 preview verification failed'}
 $normalV3Editor=Get-Content (Join-Path $run 'unity-normal-v3-editor-report.json') -Raw|ConvertFrom-Json
 if(-not $normalV3Editor.allPassed){throw 'Unity Editor version 3 normal play verification failed'}
 if(-not $SkipBuild){
  Run-Process $UnityPath @('-batchmode','-quit','-projectPath',('"'+$project+'"'),'-executeMethod','PromptMatrixGame.Editor.ProjectSetup.BuildDebug','-logFile',('"'+(Join-Path $run 'build.log')+'"'))
  if(-not (Select-String -Path (Join-Path $run 'build.log') -SimpleMatch 'PROMPT_MATRIX_BUILD_OK:')){throw 'No successful build marker'}
 }
 $exe=Join-Path $repo 'TestResults/UnityBuild/Latest/PromptMatrixGame.exe'
 $serviceRoot=Join-Path $run 'service-ui-saves'
 Run-Process $exe @('-screen-fullscreen','0','-screen-width','1400','-screen-height','900','-logFile',('"'+(Join-Path $run 'player.log')+'"'),'--manifest',('"'+$manifest+'"'),'--oracle',('"'+$oracle+'"'),'--verify-report',('"'+(Join-Path $run 'unity-player-report.json')+'"'),'--capture',('"'+(Join-Path $run 'unity-player.png')+'"'),'--normal-root',('"'+$normalRoot+'"'),'--preview-root',('"'+$previewRoot+'"'),'--service-save-root',('"'+$serviceRoot+'"')) 90
 if(-not (Select-String -LiteralPath (Join-Path $run 'player.log') -SimpleMatch 'PROMPT_MATRIX_INDEPENDENT_UI_OK')){throw 'Debug Player version 4 Canvas verification failed'}
 $player=Get-Content (Join-Path $run 'unity-player-report.json') -Raw|ConvertFrom-Json
 if(-not $player.allPassed -or -not (Test-Path (Join-Path $run 'unity-player.png'))){throw 'Player verification or screenshot failed'}
 $ui=Get-Content (Join-Path $run 'unity-ui-report.json') -Raw|ConvertFrom-Json
 if(-not $ui.allPassed){throw 'Canvas button verification failed'}
 $normalPlayer=Get-Content (Join-Path $run 'unity-normal-player-report.json') -Raw|ConvertFrom-Json
 $normalUi=Get-Content (Join-Path $run 'unity-normal-ui-report.json') -Raw|ConvertFrom-Json
 if(-not $normalPlayer.allPassed -or -not $normalUi.allPassed){throw 'Debug Player normal play or normal Canvas verification failed'}
 $serviceUi=Get-Content (Join-Path $run 'unity-service-ui-report.json') -Raw|ConvertFrom-Json
 if(-not $serviceUi.allPassed -or -not (Test-Path (Join-Path $run 'unity-service-checkout.png'))){throw 'Single-seat Canvas checkout verification failed'}
 $previewPlayer=Get-Content (Join-Path $run 'unity-preview-player-report.json') -Raw|ConvertFrom-Json
 $previewUi=Get-Content (Join-Path $run 'unity-preview-ui-report.json') -Raw|ConvertFrom-Json
 if(-not $previewPlayer.allPassed -or -not $previewUi.allPassed -or $previewPlayer.comparisons -ne $previewEditor.comparisons){throw 'Debug Player version 3 preview or Canvas verification failed'}
 $normalV3Player=Get-Content (Join-Path $run 'unity-normal-v3-player-report.json') -Raw|ConvertFrom-Json
 $normalV3Ui=Get-Content (Join-Path $run 'unity-normal-v3-ui-report.json') -Raw|ConvertFrom-Json
 if(-not $normalV3Player.allPassed -or -not $normalV3Ui.allPassed -or $normalV3Player.comparisons -ne $normalV3Editor.comparisons){throw 'Debug Player version 3 normal play or Canvas verification failed'}
 $normalWpf=Get-Content (Join-Path $normalRoot 'normal-demo-report.json') -Raw|ConvertFrom-Json
 Add-Type -AssemblyName System.Drawing
 $capture=[Drawing.Bitmap]::new((Join-Path $run 'unity-player.png'))
 try{
  $colors=[Collections.Generic.HashSet[int]]::new()
  for($x=20;$x -lt $capture.Width;$x+=40){for($y=20;$y -lt $capture.Height;$y+=40){$colors.Add($capture.GetPixel($x,$y).ToArgb())|Out-Null}}
  if($colors.Count -lt 12){throw 'Captured screen is blank or still covered by the splash screen'}
 }finally{$capture.Dispose()}
 $saveChecks=& (Join-Path $PSScriptRoot 'VerifyServiceSave.ps1') -Executable $exe -RunDirectory $run -PackageDirectory (Join-Path $normalRoot 'ordered')
 $summary=[ordered]@{serviceSaveChecks=$saveChecks;allPassed=$true;screenshotNonBlank=$true;unityVersion=$player.engine;configuration=$player.configuration;editorChecks=$editorReport.checks.Count;playerChecks=$player.checks.Count;canvasChecks=$ui.checks.Count;normalWpfChecks=$normalWpf.count;normalEditorTurns=$normalEditor.turns.Count;normalPlayerTurns=$normalPlayer.turns.Count;normalCanvasChecks=$normalUi.checks.Count;serviceCanvasChecks=$serviceUi.checks.Count;runDirectory=$run;build=$exe;buildBytes=(Get-ChildItem (Split-Path $exe -Parent) -Recurse -File|Measure-Object Length -Sum).Sum}
 $summary.previewEditorComparisons=$previewEditor.comparisons
 $summary.previewPlayerComparisons=$previewPlayer.comparisons
 $summary.previewCanvasChecks=$previewUi.checks.Count
 $summary.normalV3EditorComparisons=$normalV3Editor.comparisons
 $summary.normalV3PlayerComparisons=$normalV3Player.comparisons
 $summary.normalV3CanvasChecks=$normalV3Ui.checks.Count
 [IO.File]::WriteAllText((Join-Path $run 'summary.json'),($summary|ConvertTo-Json -Depth 10))
 $summary|ConvertTo-Json -Depth 10
}finally{
 Remove-Item Env:PROMPT_MATRIX_MANIFEST -ErrorAction SilentlyContinue
 Remove-Item Env:PROMPT_MATRIX_ORACLE -ErrorAction SilentlyContinue
 Remove-Item Env:PROMPT_MATRIX_REPORT -ErrorAction SilentlyContinue
 Remove-Item Env:PROMPT_MATRIX_NORMAL_ROOT -ErrorAction SilentlyContinue
 Remove-Item Env:PROMPT_MATRIX_PREVIEW_ROOT -ErrorAction SilentlyContinue
}

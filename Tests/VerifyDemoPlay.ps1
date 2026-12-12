param([string]$RunDirectory)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
if (-not $RunDirectory) { $RunDirectory=Join-Path $repo ('TestResults/Demo-'+[guid]::NewGuid().ToString('N')) }
$RunDirectory=[IO.Path]::GetFullPath($RunDirectory)
New-Item -ItemType Directory -Force $RunDirectory | Out-Null
Add-Type -AssemblyName PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
$checks=[Collections.Generic.List[string]]::new()
function Assert($condition,[string]$name){if(-not $condition){throw "FAILED: $name"}; $checks.Add($name)}
$vm=[PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $RunDirectory 'characters.json'))
$vm.AddCharacter.Execute($null); $other=$vm.SelectedCharacter; $other.Name='素材未収録の従業員'
$vm.AddCharacter.Execute($null); $employee=$vm.SelectedCharacter; $employee.Name='お茶係'
$vm.FeatureList.AddFeature.Execute($null); $feature=$vm.FeatureList.SelectedFeature; $feature.Name='丁寧'; $employee.FeatureIds.Add($feature.Id)
$vm.AddCharacter.Execute($null); $customer=$vm.SelectedCharacter; $customer.Name='お客A'; $customer.CharacterType='customer_or_player'; $customer.PreferredFeatureIds.Add($feature.Id)
$vm.AddCharacter.Execute($null); $secondCustomer=$vm.SelectedCharacter; $secondCustomer.Name='お客B'; $secondCustomer.CharacterType='customer_or_player'
$vm.SelectedCharacter=$employee
$vm.InteractionList.AddInteraction.Execute($null); $vm.InteractionList.SelectedInteraction.Name='お茶を注ぐ'
$vm.Matrix.SelectedCell=@($vm.Matrix.Cells|Where-Object {$_.Action.Id -eq 'match_partner' -and $_.Reaction.Id -eq 'confused'})[0]
$candidate=$vm.Matrix.CaptureGenerationTarget()
$store=[PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $RunDirectory 'generated'))
$fixture=[IO.File]::ReadAllBytes((Join-Path $repo 'Docs/MaterialComparison/InteractionTypes/tea/images/001_001.png'))
$store.SaveImage($candidate,$fixture)
$vm.InteractionText.Current.Dialogues[0].Text='このくらいでよろしいですか？'
$vm.InteractionText.Current.Narration='注ぎ口を止め、相手の様子をうかがった。'
$vm.ImageGallery.Refresh(); Assert ($vm.ImageGallery.TryAdopt()) 'Fixture adopted'
$adoptionBefore=[IO.File]::ReadAllText((Join-Path $RunDirectory 'cell-texts.json'))
$vm.DataExport.OutputDirectory=Join-Path $RunDirectory 'exports'
Assert ($vm.DataExport.TryExport()) 'Fixture exported through production exporter'
$root=Join-Path $RunDirectory 'moved-package'
[IO.Directory]::Move($vm.DataExport.LastExportDirectory,$root)
[IO.Directory]::Move((Join-Path $RunDirectory 'generated'),(Join-Path $RunDirectory 'source-not-available'))
$manifest=Join-Path $root 'manifest.json'; $image=Join-Path $root 'images/image.png'
$manifestText=[IO.File]::ReadAllText($manifest); $imageBytes=[IO.File]::ReadAllBytes($image)
$manifestHash=(Get-FileHash $manifest).Hash; $imageHash=(Get-FileHash $image).Hash
$d=$vm.DemoPlay
Assert (-not $d.TryStart() -and -not $d.TryPlay($null)) 'No package cannot start or play'
Assert ($d.TryLoad($manifest)) ('Moved package loads: '+$d.Message)
Assert ($d.Employees.Count -eq 2 -and $d.Customers.Count -eq 2 -and $d.Interactions.Count -eq 1) 'Participants filtered by role'
Assert ($d.SelectedEmployee.Id -eq $employee.Id) 'Included employee selected by default'
Assert ($d.MatchingFeatures -eq '丁寧') 'Preferred features match employee features'
Assert ($d.AvailableActions.Count -eq 1 -and $d.AvailableActions[0].Id -eq 'match_partner') 'Only included action offered'
$d.SelectedEmployee=$d.Employees[0]
Assert (-not $d.CanStart -and $d.AvailableActions.Count -eq 0 -and $d.SelectionStatus.Contains('未収録')) 'Employee without included cell cannot start'
$d.SelectedEmployee=@($d.Employees|Where-Object {$_.Id -eq $employee.Id})[0]
Assert ($d.TryStart() -and $d.IsPlaying -and $d.TurnCount -eq 0) 'Start waits for an action'
$selectedId=$d.SelectedCustomer.Id; $d.SelectedCustomer=$d.Customers[1]
Assert ($d.SelectedCustomer.Id -eq $selectedId -and -not $d.IsChoosing) 'Participants locked during session'
$unknown=[PromptMatrixStudio.Models.PackageLabel]::new();$unknown.Id='start';$unknown.Name='行動開始'
Assert (-not $d.TryPlay($unknown) -and $d.TurnCount -eq 0) 'Unincluded action cannot consume turn'
$action=$d.AvailableActions[0]
Assert ($d.TryPlay($action)) 'Included action plays'
Assert ($d.IsShowingResult -and $d.TurnCount -eq 1 -and $null -ne $d.ResultImage) 'Image decoded before result committed'
Assert ($d.ResultCandidateId -eq $candidate.Id -and $d.ResultDialogue -eq 'このくらいでよろしいですか？' -and $d.ResultNarration -eq '注ぎ口を止め、相手の様子をうかがった。') 'Image and Japanese text from same adopted candidate'
Assert ($d.ResultReaction -eq '戸惑い' -and $d.SpeakerName -eq 'お茶係') 'Fixed reaction and employee speaker shown'
Assert (-not $d.TryPlay($action) -and -not $d.TryStart() -and $d.TurnCount -eq 1) 'Repeated action or start does not advance twice'
Assert ($d.FinishSession() -and $d.IsFinished -and $d.TurnCount -eq 1) 'One turn ends session'
Assert (-not $d.FinishSession() -and -not $d.TryPlay($action)) 'Finished session cannot process another result'
Assert ($d.ReplaySession() -and $d.IsPlaying -and $d.TurnCount -eq 0 -and $null -eq $d.ResultImage) 'Replay clears old result and turn'
Assert ($d.TryPlay($action) -and $d.ResultCandidateId -eq $candidate.Id) 'Replay uses same adopted candidate'
$d.ResetParticipants(); $d.SelectedCustomer=$d.Customers[1]
Assert ($d.MatchingFeatures -eq 'なし') 'Another customer has independent preferences'
Assert ($d.TryStart() -and $d.TryPlay($action) -and $d.ResultCandidateId -eq $candidate.Id) 'Different customer still resolves employee cell'
Assert ([IO.File]::ReadAllText((Join-Path $RunDirectory 'cell-texts.json')) -eq $adoptionBefore) 'Demo leaves authoring adoption unchanged'
Assert ((Get-FileHash $manifest).Hash -eq $manifestHash -and (Get-FileHash $image).Hash -eq $imageHash) 'Demo leaves exported package unchanged'
$d.ResetParticipants(); Assert ($d.IsChoosing -and $null -eq $d.ResultImage -and $d.TurnCount -eq 0) 'Choose participants resets session'
Assert ($d.TryStart()) 'New session ready for missing-image test'
[IO.File]::Delete($image)
Assert (-not $d.TryPlay($action) -and $d.IsPlaying -and $d.TurnCount -eq 0 -and $null -eq $d.ResultImage -and $d.Message.Contains('相手に合わせる')) 'Image removed after load identifies cell without consuming turn'
[IO.File]::WriteAllBytes($image,[byte[]](1,2,3))
Assert (-not $d.TryPlay($action) -and $d.TurnCount -eq 0) 'Corrupt image during play does not consume turn'
[IO.File]::WriteAllBytes($image,$imageBytes)
Assert ($d.TryPlay($action)) 'Restored asset can be retried'
Assert (-not $d.TryLoad('') -and $d.Employees.Count -eq 0 -and $null -eq $d.ResultImage -and -not $d.CanStart) 'Failed replacement clears previous package and results'
Assert (-not $d.TryLoad((Join-Path $root 'other.json'))) 'Non-manifest filename rejected'
[IO.File]::WriteAllText($manifest,'{ invalid json')
Assert (-not $d.TryLoad($manifest) -and $d.Message.Contains('読み込めません')) 'Malformed manifest rejected with message'
[IO.File]::WriteAllText($manifest,($manifestText -replace '"schema_version": 1','"schema_version": 99'))
Assert (-not $d.TryLoad($manifest)) 'Unsupported schema rejected'
[IO.File]::WriteAllText($manifest,$manifestText)
[IO.File]::Delete($image)
Assert (-not $d.TryLoad($manifest) -and -not $d.CanStart) 'Missing package image rejected at load'
[IO.File]::WriteAllBytes($image,$imageBytes)
$withoutCustomer=$manifestText -replace 'customer_or_player','employee'
[IO.File]::WriteAllText($manifest,$withoutCustomer)
Assert ($d.TryLoad($manifest) -and -not $d.CanStart -and $d.SelectionStatus.Contains('客、またはプレイヤーが不足')) 'Missing customer role explained'
$withoutEmployee=$manifestText -replace 'employee','customer_or_player'
[IO.File]::WriteAllText($manifest,$withoutEmployee)
Assert ($d.TryLoad($manifest) -and -not $d.CanStart -and $d.SelectionStatus.Contains('従業員が不足')) 'Missing employee role explained'
[IO.File]::WriteAllText($manifest,$manifestText)
Assert ($d.TryLoad($manifest) -and $d.TryStart() -and $d.TryPlay($d.AvailableActions[0])) 'Valid package recovers after failures'
# Render the actual tab using only test data, without displaying a window.
$app=[PromptMatrixStudio.App]::new();$app.InitializeComponent()
$app.ShutdownMode=[System.Windows.ShutdownMode]::OnExplicitShutdown
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content;$tabs=@($panel.Children|Where-Object {$_ -is [System.Windows.Controls.TabControl]})[0]
$tabs.SelectedItem=@($tabs.Items|Where-Object {$_.Header -eq 'デモプレイ'})[0]
foreach($theme in @('Light','Dark')){
 $vm.Settings.SelectedTheme= $(if($theme -eq 'Light'){'Dark'}else{'Light'});$vm.Settings.SelectedTheme=$theme
 $panel.Measure([System.Windows.Size]::new(1450,1100));$panel.Arrange([System.Windows.Rect]::new(0,0,1450,1100));$panel.UpdateLayout()
 $bitmap=[System.Windows.Media.Imaging.RenderTargetBitmap]::new(1450,1100,96,96,[System.Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($panel)
 $encoder=[System.Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $stream=[IO.File]::Create((Join-Path $RunDirectory ('demo-'+$theme+'.png')));try{$encoder.Save($stream)}finally{$stream.Dispose()}
}
$window.Close()
$report=[ordered]@{configuration='Debug';count=$checks.Count;allPassed=$true;checks=$checks;runDirectory=$RunDirectory}
[IO.File]::WriteAllText((Join-Path $RunDirectory 'verification-report.json'),($report|ConvertTo-Json -Depth 10))
$report|ConvertTo-Json -Depth 10

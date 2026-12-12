param([string]$RunDirectory)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
if (-not $RunDirectory) { $RunDirectory=Join-Path $repo ('TestResults/Export-'+[guid]::NewGuid().ToString('N')) }
$RunDirectory=[IO.Path]::GetFullPath($RunDirectory)
New-Item -ItemType Directory -Force $RunDirectory | Out-Null
Add-Type -AssemblyName PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
$checks=[Collections.Generic.List[string]]::new()
function Assert($condition,[string]$name) { if(-not $condition){throw "FAILED: $name"}; $checks.Add($name) }
function Expect-Rejected([scriptblock]$operation,[string]$name) {
 $rejected=$false
 try { & $operation | Out-Null } catch { $rejected=$true }
 Assert $rejected $name
}
$vm=[PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $RunDirectory 'characters.json'))
Assert (-not $vm.DataExport.TryCheck()) 'No selection rejected'
$vm.AddCharacter.Execute($null); $employee=$vm.SelectedCharacter; $employee.Name='検証用の従業員'; $employee.Prompt='PRIVATE_CHARACTER_PROMPT'
$vm.FeatureList.AddFeature.Execute($null); $feature=$vm.FeatureList.SelectedFeature; $feature.Name='丁寧'; $feature.ImagePrompt='PRIVATE_FEATURE_PROMPT'
$employee.FeatureIds.Add($feature.Id)
$vm.AddCharacter.Execute($null); $customer=$vm.SelectedCharacter; $customer.Name='検証用のお客'; $customer.CharacterType='customer_or_player'; $customer.PreferredFeatureIds.Add($feature.Id)
$vm.SelectedCharacter=$employee
$vm.InteractionList.AddInteraction.Execute($null); $interaction=$vm.InteractionList.SelectedInteraction; $interaction.Name='お茶の交流'
$vm.Matrix.SelectedCell=@($vm.Matrix.Cells|Where-Object {$_.Action.Id -eq 'match_partner' -and $_.Reaction.Id -eq 'confused'})[0]
Assert (-not $vm.DataExport.TryCheck()) 'Unadopted cell rejected'
$store=[PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $RunDirectory 'generated'))
$candidate=$vm.Matrix.CaptureGenerationTarget()
$fixture=[IO.File]::ReadAllBytes((Join-Path $repo 'Docs/MaterialComparison/InteractionTypes/tea/images/001_001.png'))
$store.SaveImage($candidate,$fixture)
$vm.InteractionText.Current.Dialogues[0].Text='採用したセリフです。'
$vm.InteractionText.Current.Narration='採用した描写文です。'
$vm.ImageGallery.Refresh()
Assert ($vm.ImageGallery.TryAdopt()) 'Adoption saved'
Assert ($null -ne $vm.DataExport.Preview) 'Adoption updates export preview'
$vm.DataExport.CheckInteraction.Execute($null)
$inspection=$vm.DataExport.InteractionInspection
Assert ($inspection -match '対象 48 セル、採用済み 1 セル、出力可能 1 セル' -and $inspection -match '相手に合わせる × 通常：未採用') 'Full inspection counts enabled cells, including unvisited ones'
Assert ($vm.DataExport.LastExportDirectory -eq $null) 'Full inspection does not publish a package'
$vm.InteractionText.Current.Dialogues[0].Text='まだ採用していない編集内容'
$vm.InteractionText.Current.Narration='編集後の描写文'
$unadopted=$vm.Matrix.CaptureGenerationTarget(); $store.SaveImage($unadopted,$fixture)
$vm.ImageGallery.Refresh(); $vm.ImageGallery.SelectedCandidate=@($vm.ImageGallery.Candidates|Where-Object {$_.Candidate.Id -eq $unadopted.Id})[0]
Assert (-not $vm.DataExport.TryExport()) 'Empty destination rejected'
$vm.DataExport.OutputDirectory=Join-Path $RunDirectory 'exports'
Assert ($vm.DataExport.TryExport()) ('Export succeeds: '+$vm.DataExport.Message)
$first=$vm.DataExport.LastExportDirectory
$package=[PromptMatrixStudio.Services.GamePackageStorage]::Load($first)
$scene=$package.Scenes[0]; $variant=$scene.Variants[0]
Assert ($package.SchemaVersion -eq 1 -and $package.Scope.Mode -eq 'partial' -and $package.Scope.Cells.Count -eq 1) 'Version and explicit one-cell partial scope'
Assert ($scene.CharacterId -eq $employee.Id -and $scene.InteractionId -eq $interaction.Id -and $scene.ActionId -eq 'match_partner' -and $scene.ReactionId -eq 'confused') 'Four selection IDs preserved'
Assert ($variant.Id -eq $candidate.Id -and $scene.Variants.Count -eq 1) 'Only adopted candidate exported despite other gallery selection'
Assert ($variant.Dialogue['ja'] -eq '採用したセリフです。' -and $variant.Narration['ja'] -eq '採用した描写文です。') 'Adopted text snapshot preserved'
Assert ($package.Characters.Count -eq 2 -and $package.Features.Count -eq 1 -and $package.Characters[1].PreferredFeatureIds[0] -eq $feature.Id) 'Participant roles, features and preferences exported'
$raw=[IO.File]::ReadAllText((Join-Path $first 'manifest.json'))
Assert ($raw -notmatch 'PRIVATE_|Positive|Workflow|ServerUrl|generated|CandidateId') 'No authoring prompts, history or source paths'
Assert (@(Get-ChildItem $first -File -Recurse).Count -eq 2) 'Only manifest and adopted image written'
Assert ($vm.DataExport.TryExport()) 'Repeated export succeeds'
Assert ($first -ne $vm.DataExport.LastExportDirectory -and (Test-Path $first)) 'Repeated export preserves previous package'
$moved=Join-Path $RunDirectory 'moved-package'
[IO.Directory]::Move($first,$moved)
$loaded=[PromptMatrixStudio.Services.GamePackageStorage]::Load($moved)
$resolved=[PromptMatrixStudio.Services.GamePackageStorage]::ResolveImage($moved,$loaded.Scenes[0].Variants[0].Image)
Assert ((Test-Path $resolved) -and ([PromptMatrixStudio.Services.GamePackageStorage]::ReadImage($resolved).PixelWidth -gt 0)) 'Moved package resolves image and Japanese text without source path'
$reloaded=[PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $RunDirectory 'characters.json'))
$reloaded.Matrix.SelectedCell=@($reloaded.Matrix.Cells|Where-Object {$_.Action.Id -eq 'match_partner' -and $_.Reaction.Id -eq 'confused'})[0]
Assert ($reloaded.DataExport.TryCheck()) 'Saved adoption works after reload'
$imagePath=$store.ImagePath($candidate)
$original=[IO.File]::ReadAllBytes($imagePath)
[IO.File]::Delete($imagePath)
Assert (-not $vm.DataExport.TryExport() -and $vm.DataExport.Message.Contains('相手に合わせる')) 'Missing adopted image rejected with cell label'
$vm.DataExport.CheckInteraction.Execute($null)
$inspection=$vm.DataExport.InteractionInspection
Assert ($inspection -match '採用済み 1 セル、出力可能 0 セル' -and $inspection -match '相手に合わせる × 戸惑い：採用画像のファイルが見つかりません') 'Missing image remains adopted and has a cell-specific reason'
[IO.File]::WriteAllBytes($imagePath,[byte[]](1,2,3,4))
Assert (-not $vm.DataExport.TryCheck()) 'Corrupt image rejected'
[IO.File]::WriteAllBytes($imagePath,$original)
$candidate.ReactionId='normal'; $store.Save($candidate)
Assert (-not $vm.DataExport.TryExport()) 'Mismatched candidate cell rejected'
$candidate.ReactionId='confused'; $store.Save($candidate)
$employee.FeatureIds.Add('missing-feature')
Assert (-not $vm.DataExport.TryExport()) 'Unregistered feature rejected'
$employee.FeatureIds.Remove('missing-feature')|Out-Null
$employee.FeatureIds.Add($feature.Id)
Assert (-not $vm.DataExport.TryExport()) 'Duplicate feature reference rejected'
$employee.FeatureIds.RemoveAt($employee.FeatureIds.Count-1)
$customer.CharacterType='invalid'
Assert (-not $vm.DataExport.TryExport()) 'Invalid participant role rejected'
$customer.CharacterType='customer_or_player'
$adoption=$vm.InteractionText.Current.Adoption; $adoption.Dialogue=' '
Assert (-not $vm.DataExport.TryExport()) 'Missing adopted dialogue rejected'
$adoption.Dialogue='採用したセリフです。'
$adoption.Narration=' '
Assert (-not $vm.DataExport.TryExport()) 'Missing adopted narration rejected'
$vm.DataExport.CheckInteraction.Execute($null)
Assert ($vm.DataExport.InteractionInspection -match '採用済み 1 セル、出力可能 0 セル' -and $vm.DataExport.InteractionInspection -match '相手に合わせる × 戸惑い：採用済みのセリフまたは描写文が不足') 'Full inspection identifies incomplete adopted text'
$adoption.Narration='採用した描写文です。'
$package.Characters.Add($package.Characters[0])
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($package) } 'Duplicate character ID rejected'
$package.Characters.RemoveAt($package.Characters.Count-1)
foreach($badPath in @('../outside.png','C:/outside.png','images/../../outside.png','images\outside.png')){
 Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::ResolveImage($moved,$badPath) } ('Unsafe image path rejected: '+$badPath)
}
$brokenRoot=Join-Path $RunDirectory 'broken-export'
New-Item -ItemType Directory -Force $brokenRoot | Out-Null
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Export($brokenRoot,$package,[byte[]](1,2,3)) } 'Corrupt staged image prevents publication'
Assert (@(Get-ChildItem $brokenRoot -Force).Count -eq 0) 'Failed publication cleans only its staging directory'
$manifestPath=Join-Path $moved 'manifest.json'
$manifestText=[IO.File]::ReadAllText($manifestPath)
[IO.File]::WriteAllText($manifestPath,($manifestText -replace '"schema_version": 1,',''))
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Load($moved) } 'Missing schema rejected'
[IO.File]::WriteAllText($manifestPath,$manifestText)
$loaded.SchemaVersion=99
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($loaded) } 'Unsupported schema rejected'
$loaded.SchemaVersion=1; $loaded.Scope.Cells[0].ActionId='start'
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($loaded) } 'Scope and scene mismatch rejected'
$invalidOutput=Join-Path $RunDirectory 'not-a-directory'; [IO.File]::WriteAllText($invalidOutput,'existing')
$vm.DataExport.OutputDirectory=$invalidOutput
Assert (-not $vm.DataExport.TryExport() -and [IO.File]::ReadAllText($invalidOutput) -eq 'existing') 'Output I/O failure preserves existing file'
Assert (@(Get-ChildItem (Join-Path $RunDirectory 'exports') -Filter '.staging-*').Count -eq 0) 'No incomplete staging package remains'
$vm.DataExport.OutputDirectory=Join-Path $RunDirectory 'exports'
Assert ($vm.DataExport.TryCheck()) 'Valid state restored'
$action=$vm.Matrix.SelectedCell.Action
$action.Enabled=$false
Assert ($vm.DataExport.InteractionInspection -notmatch '対象 48 セル') 'Changing enabled actions clears the previous inspection'
$vm.DataExport.CheckInteraction.Execute($null)
Assert ($vm.DataExport.InteractionInspection -match '対象 42 セル、採用済み 0 セル、出力可能 0 セル' -and $vm.DataExport.InteractionInspection -notmatch '相手に合わせる ×') 'Disabled action and its adopted cell are excluded'
$vm.SelectedCharacter=$customer
$vm.DataExport.CheckInteraction.Execute($null)
Assert ($vm.DataExport.InteractionInspection -eq '従業員と交流を選択してください。') 'Full inspection requires an employee'
$vm.SelectedCharacter=$employee
$action.Enabled=$true
# Render both themes without opening a visible application window.
$app=[PromptMatrixStudio.App]::new(); $app.InitializeComponent()
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content; $tabs=@($panel.Children|Where-Object {$_ -is [System.Windows.Controls.TabControl]})[0]
$tabs.SelectedItem=@($tabs.Items|Where-Object {$_.Header -eq 'データ出力'})[0]
foreach($theme in @('Light','Dark')) {
 $vm.Settings.SelectedTheme=$theme
 $panel.Measure([System.Windows.Size]::new(1450,1000)); $panel.Arrange([System.Windows.Rect]::new(0,0,1450,1000)); $panel.UpdateLayout()
 $bitmap=[System.Windows.Media.Imaging.RenderTargetBitmap]::new(1450,1000,96,96,[System.Windows.Media.PixelFormats]::Pbgra32); $bitmap.Render($panel)
 $encoder=[System.Windows.Media.Imaging.PngBitmapEncoder]::new(); $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $stream=[IO.File]::Create((Join-Path $RunDirectory ('export-'+$theme+'.png')))
 try {$encoder.Save($stream)} finally {$stream.Dispose()}
}
$window.Close()
$report=[ordered]@{ configuration='Debug'; checks=$checks; count=$checks.Count; allPassed=$true; runDirectory=$RunDirectory }
[IO.File]::WriteAllText((Join-Path $RunDirectory 'verification-report.json'),($report|ConvertTo-Json -Depth 10))
$report | ConvertTo-Json -Depth 10

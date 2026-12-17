param([string]$RunDirectory,[switch]$WritePreviewOracle)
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
$vm.AddCharacter.Execute($null); $customer=$vm.SelectedCharacter; $customer.Name='検証用のお客'; $customer.StudioRole='customer'; $customer.PreferredFeatureIds.Add($feature.Id)
$vm.SelectedCharacter=$employee
$vm.InteractionList.AddInteraction.Execute($null); $interaction=$vm.InteractionList.SelectedInteraction; $interaction.Name='お茶の交流'
$vm.Matrix.SelectedCell=@($vm.Matrix.Cells|Where-Object {$_.Action.Id -eq 'match_partner' -and $_.Reaction.Id -eq 'confused'})[0]
Assert (-not $vm.DataExport.TryCheck()) 'Unadopted cell rejected'
$store=[PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $RunDirectory 'generated'))
$candidate=$vm.Matrix.CaptureGenerationTarget()
$fixture=[IO.File]::ReadAllBytes((Join-Path $repo 'Docs/MaterialComparison/InteractionTypes/tea/images/001_001.png'))
$store.SaveImage($candidate,$fixture)
# Studio adoption can precede the narration required by legacy exports.
$vm.ImageGallery.Refresh()
$text = $vm.InteractionText.Current
Assert (!$vm.ImageGallery.CanAdopt) 'An empty employee line cannot be adopted'
$text.Dialogues[0].Text = 'single'
Assert ($vm.ImageGallery.CanAdopt -and $vm.ImageGallery.TryAdopt()) 'Adopt image and one employee line alone'
function Read-SavedAdoption {
    $loaded = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $RunDirectory 'characters.json'))
    $loaded.Matrix.SelectedCell = @($loaded.Matrix.Cells | Where-Object {$_.Action.Id -eq 'match_partner' -and $_.Reaction.Id -eq 'confused'})[0]
    $loaded.InteractionText.Current.Adoption
}
$saved = Read-SavedAdoption
Assert ($saved.Dialogue -eq 'single' -and !$saved.Narration -and $saved.CandidateId -eq $candidate.Id) 'Reload dialogue-only adoption'
Assert (!$vm.DataExport.TryCheck() -and $vm.DataExport.Message -match '1案目に発言後の描写がありません。版1') 'Version 1 requires narration'
$single = $text.Adoption
Assert ($vm.ImageGallery.TryReadoptNarrations($single,@('legacy')) -and $vm.DataExport.TryCheck()) 'Repair version 1 without new selection'
Assert ((Read-SavedAdoption).Narration -eq 'legacy' -and !$text.Narration) 'Repair persists independently of old input'
Assert (!$vm.ImageGallery.TryReadoptNarrations($single,@('stale')) -and !$vm.ImageGallery.TryReadoptNarrations($text.Adoption,@(' '))) 'Reject stale edits and blank replacements'
foreach ($line in 'one','two',' three ') {
    $text.TextDrafts.Add([PromptMatrixStudio.Models.SceneTextDraft]@{ EmployeeDialogue=$line })
}
$text.TextDrafts[2].EmployeeDialogue = ' one '
Assert (!$vm.ImageGallery.TryAdoptThreeDrafts() -and $text.Adoption.Dialogue -eq 'single') 'Duplicate rejection keeps adoption'
$text.TextDrafts[2].EmployeeDialogue = ' '
Assert (!$vm.ImageGallery.TryAdoptThreeDrafts()) 'Three drafts require three employee lines'
$text.TextDrafts[2].EmployeeDialogue = 'three'
Assert ($vm.ImageGallery.TryAdoptThreeDrafts()) 'Adopt image and three employee lines alone'
$text.TextDrafts[1].EmployeeDialogue = 'edited'
$saved = Read-SavedAdoption
Assert ($saved.TextCount -eq 3 -and $saved.Dialogue -eq 'one' -and ($saved.AdditionalText.EmployeeDialogue -join ',') -eq 'two,three' -and !$saved.AdditionalText[0].Narration) 'Reload three independent snapshots'
$text.TextDrafts[0].Narration = 'main description'
Assert ($vm.ImageGallery.TryAdoptThreeDrafts() -and $vm.DataExport.TryCheck()) 'Version 1 needs only first narration'
$vm.DataExport.IncludeMatchPartner = $true
Assert (!$vm.DataExport.TryPrepareNormalPlay($false) -and $vm.DataExport.Message -match '相手に合わせる × 戸惑い：採用済みの2案目に発言後の描写がありません。版2') 'Version 2 identifies missing second narration'
Assert (!$vm.DataExport.TryPrepareInteraction($false) -and $vm.DataExport.InteractionInspection -match '相手に合わせる × 戸惑い：採用済みの2案目に発言後の描写がありません。版3') 'Version 3 identifies missing second narration'
$original = $text.Adoption
Assert (!$vm.DataExport.TryPrepareAll($false) -and @($vm.DataExport.AllIssues | Where-Object CanEditNarration).Count -eq 1) 'Repair offered for missing adopted narration'
$dialog = [PromptMatrixStudio.Views.LegacyNarrationWindow]::new($vm,$original)
Assert ($dialog.FindName('Rows').Items.Count -eq 3 -and $dialog.FindName('Rows').Items[0].Narration -eq 'main description') 'Editor reads adopted variants'
$dialog.Close()
$text.TextDrafts[1].EmployeeDialogue='unsaved draft change'
Assert ($vm.ImageGallery.TryReadoptNarrations($original,@('main description','second','third'))) 'Repair later variants'
$saved = Read-SavedAdoption
Assert ($saved.CandidateId -eq $original.CandidateId -and $saved.AdditionalText[0].Id -eq $original.AdditionalText[0].Id -and $saved.AdditionalText[0].EmployeeDialogue -eq 'edited' -and ($saved.AdditionalText.Narration -join ',') -eq 'second,third' -and !$original.AdditionalText[0].Narration -and !$text.TextDrafts[1].Narration) 'Keep adoption IDs, snapshot and draft separate'
$text.TextDrafts.Clear()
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
Assert ($vm.DataExport.InteractionInspection -match '採用済み 1 セル、出力可能 0 セル' -and $vm.DataExport.InteractionInspection -match '相手に合わせる × 戸惑い：採用済みの1案目に発言後の描写がありません') 'Full inspection identifies incomplete adopted text'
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
$app=[PromptMatrixStudio.App]::new(); $app.InitializeComponent(); $app.ShutdownMode='OnExplicitShutdown'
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

# Version 3 includes the complete Matrix for the selected employee and interaction.
$vm.DataExport.OutputDirectory=Join-Path $RunDirectory 'interaction-exports'
foreach($item in $interaction.Actions){ $item.Enabled=$item.Id -in @('match_partner','start') }
Assert (-not $vm.DataExport.TryPrepareInteraction($true) -and $vm.DataExport.InteractionInspection -match '対象 12 セル、採用済み 1 セル、出力可能 1 セル' -and $vm.DataExport.InteractionInspection -match '未採用' -and -not (Test-Path $vm.DataExport.OutputDirectory)) 'Missing cells block version 3 publication'
$expected=@{}
$sourceImages=@{}
$imageWidths=@{}
Add-Type -AssemblyName System.Drawing
foreach($cell in $vm.Matrix.Cells){
 $vm.Matrix.SelectedCell=$cell
 $text=$vm.InteractionText.Current
 $key=$cell.Action.Id+'/'+$cell.Reaction.Id
 if($null -ne $text.Adoption){
  $sourceImages[$key]=$imagePath
 } else {
  $target=$vm.Matrix.CaptureGenerationTarget()
  $sourceBitmap=[Drawing.Bitmap]::new(10+$expected.Count,2)
  $buffer=[IO.MemoryStream]::new()
  try {
   $sourceBitmap.SetPixel(0,0,[Drawing.Color]::Blue)
   $sourceBitmap.Save($buffer,[Drawing.Imaging.ImageFormat]::Png)
   $store.SaveImage($target,$buffer.ToArray())
  } finally { $sourceBitmap.Dispose(); $buffer.Dispose() }
  $sourceImages[$key]=$store.ImagePath($target)
  $vm.ImageGallery.Refresh()
  if($key -eq 'start/normal'){
   foreach($i in 1..3){
    $draft=[PromptMatrixStudio.Models.SceneTextDraft]::new()
    $draft.CustomerDialogue="客 $i"
    $draft.PlayerDialogue="プレイヤー $i"
    $draft.PreDialogueNarration="地の文 $i"
    $draft.EmployeeDialogue="従業員 $i"
    if ($i -ne 3) { $draft.Narration="描写 $i" }
    $draft.ImagePrompt='PRIVATE_DRAFT_IMAGE_PROMPT'
    $text.TextDrafts.Add($draft)
   }
   Assert ($vm.ImageGallery.TryAdoptThreeDrafts()) 'Three variants adopted for version 3'
   Assert ($vm.ImageGallery.TryReadoptNarrations($text.Adoption,@('描写 1','描写 2','描写 3'))) 'Export repaired third narration with existing speaker texts'
  } else {
   $text.Dialogues[0].Text="セリフ $key"
   $text.Narration="描写 $key"
   Assert ($vm.ImageGallery.TryAdopt()) "Adopt version 3 cell $key"
  }
 }
 $expected[$key]=$text.Adoption
 $imageWidths[$key]=[PromptMatrixStudio.Services.GamePackageStorage]::ReadImage($sourceImages[$key]).PixelWidth
}

Assert ($vm.DataExport.TryPrepareInteraction($false) -and -not (Test-Path $vm.DataExport.OutputDirectory)) 'Complete interaction inspection does not create files'
$damaged=$sourceImages['start/normal']
[IO.File]::Move($damaged,"$damaged.off")
try {
 Assert (-not $vm.DataExport.TryPrepareInteraction($true) -and $vm.DataExport.InteractionInspection -match '出力可能 11 セル' -and $vm.DataExport.InteractionInspection -match '行動開始（切り替え） × 通常：採用画像のファイルが見つかりません' -and -not (Test-Path $vm.DataExport.OutputDirectory)) 'Image removed after inspection blocks version 3 publication'
} finally { [IO.File]::Move("$damaged.off",$damaged) }
$three=$expected['start/normal']
$thirdNarration=$three.AdditionalText[1].Narration
$three.AdditionalText[1].Narration=' '
try {
 Assert (-not $vm.DataExport.TryPrepareInteraction($true) -and $vm.DataExport.InteractionInspection -match '行動開始（切り替え） × 通常：採用済みの3案目に発言後の描写がありません') 'Missing text in a later variant names the cell and blocks publication'
} finally { $three.AdditionalText[1].Narration=$thirdNarration }

$vm.DataExport.ExportInteraction.Execute($null)
$fullDir=$vm.DataExport.LastExportDirectory
Assert ((Split-Path $fullDir -Leaf) -like 'interaction-*' -and $vm.DataExport.InteractionInspection -match 'この交流をすべて出力しました') 'Interaction command publishes a new version 3 folder'
$fullMoved=Join-Path $RunDirectory 'moved-interaction'
[IO.Directory]::Move($fullDir,$fullMoved)
[IO.Directory]::Move((Join-Path $RunDirectory 'generated'),(Join-Path $RunDirectory 'generated-offline'))
$full=[PromptMatrixStudio.Services.GamePackageStorage]::Load($fullMoved)
Assert ($full.SchemaVersion -eq 3 -and $full.RuleVersion -eq 0 -and $full.Scope.Mode -eq 'interaction' -and $full.Scope.Cells.Count -eq 12 -and $full.Scenes.Count -eq $expected.Count) 'Moved version 3 package reloads all 12 cells without authoring images'
Assert ($full.Interactions[0].Actions.Count -eq 2 -and $full.Interactions[0].Reactions.Count -eq 6 -and @((Get-ChildItem (Join-Path $fullMoved 'images') -File)).Count -eq 12) 'Enabled actions, all reactions and one PNG per cell'
foreach($entry in $full.Scenes){
 $key=$entry.ActionId+'/'+$entry.ReactionId
 $snapshot=$expected[$key]
 Assert ($entry.CharacterId -eq $employee.Id -and $entry.InteractionId -eq $interaction.Id -and $entry.Variants[0].Id -eq $snapshot.CandidateId -and $entry.Variants[0].Dialogue['ja'] -eq $snapshot.Dialogue -and $entry.Variants[0].Narration['ja'] -eq $snapshot.Narration) "Version 3 preserved cell $key"
 $publishedImage=[PromptMatrixStudio.Services.GamePackageStorage]::ResolveImage($fullMoved,$entry.Variants[0].Image)
 Assert ([PromptMatrixStudio.Services.GamePackageStorage]::ReadImage($publishedImage).PixelWidth -eq $imageWidths[$key]) "Version 3 preserved the image for cell $key"
}
$main=$full.Scenes | Where-Object { $_.ActionId -eq 'start' -and $_.ReactionId -eq 'normal' }
Assert ($main.Variants.Count -eq 3 -and @($main.Variants.Image | Select-Object -Unique).Count -eq 1 -and $main.Variants[1].Id -eq $three.AdditionalText[0].Id) 'Three variants share their adopted image and retain order'
foreach($i in 1..3){
 $variant=$main.Variants[$i-1]
 Assert ($variant.CustomerDialogue['ja'] -eq "客 $i" -and $variant.PlayerDialogue['ja'] -eq "プレイヤー $i" -and $variant.PreDialogueNarration['ja'] -eq "地の文 $i" -and $variant.Dialogue['ja'] -eq "従業員 $i" -and $variant.Narration['ja'] -eq "描写 $i") "Version 3 preserved all five Japanese texts for variant $i"
}
$legacy=$full.Scenes | Where-Object { $_.ActionId -eq 'match_partner' -and $_.ReactionId -eq 'confused' }
Assert ($legacy.Variants.Count -eq 1 -and $null -eq $legacy.Variants[0].CustomerDialogue -and $null -eq $legacy.Variants[0].PlayerDialogue -and $null -eq $legacy.Variants[0].PreDialogueNarration) 'Legacy adoption leaves optional fields empty'
$fullManifest=Join-Path $fullMoved 'manifest.json'
Assert ([IO.File]::ReadAllText($fullManifest) -notmatch 'PRIVATE_|rule_version') 'Version 3 omits draft prompts and rule version'
Assert ($vm.DemoPlay.TryLoad($fullManifest) -and $vm.DemoPlay.IsNormalPlay -and $vm.DemoPlay.Employees.Count -eq 1 -and $vm.DemoPlay.AvailableActions[0].Id -eq 'match_partner' -and $vm.DemoPlay.AvailableActions.Count -eq 1) 'Demo opens the moved version 3 interaction and offers only its supported action'
$full.Scenes.RemoveAt(0)
$full.Scope.Cells.RemoveAt(0)
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($full) } 'Missing cell fails even after removing it from both scope and scenes'
$full=[PromptMatrixStudio.Services.GamePackageStorage]::Load($fullMoved)
$badImageRoot=Join-Path $RunDirectory 'broken-full-export'
$validImage=[IO.File]::ReadAllBytes((Join-Path $fullMoved $full.Scenes[0].Variants[0].Image))
$fullImages=[Collections.Generic.List[byte[]]]::new()
foreach($entry in $full.Scenes){$fullImages.Add($validImage)}
$fullImages[$fullImages.Count-1]=[byte[]](1,2,3)
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::ExportInteraction($badImageRoot,$full,$fullImages) } 'Invalid staged version 3 image prevents publication'
Assert (@(Get-ChildItem $badImageRoot -Force).Count -eq 0) 'Failed version 3 publish removes its staging folder'

# Exercise an entire library independently of the currently selected participant and interaction.
[IO.Directory]::Move((Join-Path $RunDirectory 'generated-offline'),(Join-Path $RunDirectory 'generated'))
$vm.AddCharacter.Execute($null)
$secondEmployee=$vm.SelectedCharacter
$secondEmployee.Name='もう一人の従業員'
$vm.InteractionList.AddInteraction.Execute($null)
$secondInteraction=$vm.InteractionList.SelectedInteraction
$secondInteraction.Name='別の交流'
foreach($item in $secondInteraction.Actions){ $item.Enabled=$item.Id -eq 'move_intensely' }
$vm.DataExport.OutputDirectory=Join-Path $RunDirectory 'all-exports'
$allExpected=@{}
foreach($staff in @($employee,$secondEmployee)){
 $vm.SelectedCharacter=$staff
 foreach($type in @($interaction,$secondInteraction)){
  $vm.InteractionList.SelectedInteraction=$type
  foreach($cell in $vm.Matrix.Cells){
   $vm.Matrix.SelectedCell=$cell
   $cellText=$vm.InteractionText.Current
   $key="$($staff.Id)/$($type.Id)/$($cell.Action.Id)/$($cell.Reaction.Id)"
   if($staff -eq $secondEmployee -and $type -eq $secondInteraction -and $cell.Reaction.Id -eq 'confused'){ continue }
   if($null -eq $cellText.Adoption){
    $target=$vm.Matrix.CaptureGenerationTarget()
    $store.SaveImage($target,$validImage)
    $cellText.Dialogues[0].Text="セリフ $($staff.Name)・$($type.Name)・$($cell.Label)"
    $cellText.Narration="描写 $($cell.Label)"
    $vm.ImageGallery.Refresh()
    if(-not $vm.ImageGallery.TryAdopt()){ throw "Could not adopt library fixture $key" }
   }
   $allExpected[$key]=$cellText.Adoption
  }
 }
}
$vm.SelectedCharacter=$employee
$vm.InteractionList.SelectedInteraction=$interaction
$vm.DataExport.CheckAll.Execute($null)
Assert ($vm.DataExport.AllInspection -match '従業員 2 人・交流 2 種類.*対象 36 セル、採用済み 35 セル、出力可能 35 セル' -and $vm.DataExport.AllIssues.Count -eq 1 -and $vm.DataExport.AllIssues[0].Label -eq 'もう一人の従業員／別の交流／激しく動かす × 戸惑い' -and $vm.DataExport.AllIssues[0].Reason -match '未採用') 'Library inspection lists the missing cell outside the current selection'
Assert ($vm.SelectedCharacter -eq $employee -and $vm.InteractionList.SelectedInteraction -eq $interaction) 'Library inspection preserves the selection'
$vm.DataExport.ExportAll.Execute($null)
Assert (-not (Test-Path $vm.DataExport.OutputDirectory) -and $vm.DataExport.LastExportDirectory -eq $fullDir) 'Incomplete library publishes nothing and preserves the previous output reference'

function Find-ExportButton($visual,[string]$caption){
 if($visual -is [System.Windows.Controls.Button] -and $visual.Content -ceq $caption){ return $visual }
 for($index=0; $index -lt [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($visual); $index++){
  $button=Find-ExportButton ([System.Windows.Media.VisualTreeHelper]::GetChild($visual,$index)) $caption
  if($null -ne $button){ return $button }
 }
}
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
$panel=$window.Content
$tabs=$panel.Children | Where-Object {$_ -is [System.Windows.Controls.TabControl]} | Select-Object -First 1
$tabs.SelectedItem=$tabs.Items | Where-Object Header -eq 'データ出力'
$panel.Measure([System.Windows.Size]::new(1450,1100)); $panel.Arrange([System.Windows.Rect]::new(0,0,1450,1100)); $panel.UpdateLayout()
$window.Dispatcher.Invoke([Action]{},[System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
$issueButton=Find-ExportButton $panel 'セルを開く'
Assert ($null -ne $issueButton) 'Library issue shows its navigation button'
$onClick=[System.Windows.Controls.Primitives.ButtonBase].GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic')
$onClick.Invoke($issueButton,@())
Assert ($tabs.SelectedItem.Header -eq '交流Matrix' -and $vm.SelectedCharacter -eq $secondEmployee -and $vm.InteractionList.SelectedInteraction -eq $secondInteraction -and $vm.Matrix.SelectedCell.Action.Id -eq 'move_intensely' -and $vm.Matrix.SelectedCell.Reaction.Id -eq 'confused') 'Issue button opens the exact employee, interaction and cell'
$window.Close()

$target=$vm.Matrix.CaptureGenerationTarget()
$store.SaveImage($target,$validImage)
$missingImage=$store.ImagePath($target)
$cellText=$vm.InteractionText.Current
$cellText.Dialogues[0].Text='補完したセリフ'
$cellText.Narration='補完した描写'
$cellText.CustomerDialogue='補完した客のセリフ'
$vm.ImageGallery.Refresh()
Assert ($vm.ImageGallery.TryAdopt()) 'Previously missing cell is adopted'
$allExpected["$($secondEmployee.Id)/$($secondInteraction.Id)/move_intensely/confused"]=$cellText.Adoption
$vm.SelectedCharacter=$customer
$vm.InteractionList.SelectedInteraction=$null
Assert ($vm.DataExport.TryPrepareAll($false) -and $vm.DataExport.AllIssues.Count -eq 0 -and -not (Test-Path $vm.DataExport.OutputDirectory)) 'Complete library checks successfully without an employee or interaction selected'
[IO.File]::Move($missingImage,"$missingImage.off")
try {
 Assert (-not $vm.DataExport.TryPrepareAll($true) -and $vm.DataExport.AllInspection -match '採用済み 36 セル、出力可能 35 セル' -and $vm.DataExport.AllIssues[0].Reason -match '採用画像のファイルが見つかりません' -and -not (Test-Path $vm.DataExport.OutputDirectory)) 'Library export rechecks images before creating its output'
} finally { [IO.File]::Move("$missingImage.off",$missingImage) }
$vm.DataExport.ExportAll.Execute($null)
$allFolder=$vm.DataExport.LastExportDirectory
Assert ((Split-Path $allFolder -Leaf) -like 'all-*' -and $vm.DataExport.AllInspection -match '全件を出力しました') 'Library command publishes one all-scope folder'
$allMoved=Join-Path $RunDirectory 'moved-library'
[IO.Directory]::Move($allFolder,$allMoved)
[IO.Directory]::Move((Join-Path $RunDirectory 'generated'),(Join-Path $RunDirectory 'generated-offline'))
$library=[PromptMatrixStudio.Services.GamePackageStorage]::Load($allMoved)
Assert ($library.SchemaVersion -eq 3 -and $library.Scope.Mode -eq 'all' -and $library.Interactions.Count -eq 2 -and $library.Characters.Count -eq 3 -and $library.Scope.Cells.Count -eq 36 -and $library.Scenes.Count -eq 36 -and @(Get-ChildItem (Join-Path $allMoved 'images') -File).Count -eq 36) 'Moved library loads all 36 cells plus participant definitions without authoring files'
foreach($entry in $library.Scenes){
 $key="$($entry.CharacterId)/$($entry.InteractionId)/$($entry.ActionId)/$($entry.ReactionId)"
 $snapshot=$allExpected[$key]
 if($null -eq $snapshot -or $entry.Variants[0].Id -ne $snapshot.CandidateId -or $entry.Variants[0].Dialogue['ja'] -ne $snapshot.Dialogue -or $entry.Variants[0].Narration['ja'] -ne $snapshot.Narration){ throw "Wrong library cell or adoption: $key" }
}
Assert ($library.Scenes.Count -eq $allExpected.Count) 'Every library cell retained its adopted candidate and text'
$libraryThree=$library.Scenes | Where-Object { $_.CharacterId -eq $employee.Id -and $_.InteractionId -eq $interaction.Id -and $_.ActionId -eq 'start' -and $_.ReactionId -eq 'normal' }
Assert ($libraryThree.Variants.Count -eq 3 -and $libraryThree.Variants[2].PlayerDialogue['ja'] -eq 'プレイヤー 3') 'Library preserves all three adopted text variants'

# Use the preview tab controls with the published packages after moving the source images away.
function Find-PreviewElement($visual,[string]$name){
 if([System.Windows.Automation.AutomationProperties]::GetName($visual) -ceq $name){ return $visual }
 for($index=0; $index -lt [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($visual); $index++){
  $element=Find-PreviewElement ([System.Windows.Media.VisualTreeHelper]::GetChild($visual,$index)) $name
  if($null -ne $element){ return $element }
 }
}
function Select-PreviewItem($combo,[string]$id){
 $item=$combo.Items | Where-Object Id -eq $id
 $combo.SetCurrentValue([System.Windows.Controls.Primitives.Selector]::SelectedIndexProperty,$combo.Items.IndexOf($item))
}
$window=[PromptMatrixStudio.Views.MainWindow]::new($vm)
try {
 $panel=$window.Content
 $tabs=$panel.Children | Where-Object {$_ -is [System.Windows.Controls.TabControl]} | Select-Object -First 1
 $tabs.SelectedItem=$tabs.Items | Where-Object Header -eq '収録素材の確認'
 $panel.Measure([System.Windows.Size]::new(1450,1100)); $panel.Arrange([System.Windows.Rect]::new(0,0,1450,1100)); $panel.UpdateLayout()
 $window.Dispatcher.Invoke([Action]{},[System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
 $previewPath=Find-PreviewElement $panel '版3・版4パッケージのmanifest.json'
 $loadPreview=Find-ExportButton $panel '読込'
 $employeeChoice=Find-PreviewElement $panel '収録セルの従業員'
 $interactionChoice=Find-PreviewElement $panel '収録セルの交流'
 $actionChoice=Find-PreviewElement $panel '収録セルの行動'
 $reactionChoice=Find-PreviewElement $panel '収録セルの反応'
 $roleChoice=Find-PreviewElement $panel '相手役'
 $variantChoice=Find-PreviewElement $panel '収録セルの文章案'
 $previewImage=Find-PreviewElement $panel '収録セルの採用画像'
 $previewLines=Find-PreviewElement $panel '収録セルの文章'
 $previewPath.Text=$fullManifest
 $onClick.Invoke($loadPreview,@())
 Assert ($employeeChoice.Items.Count -eq 1 -and $employeeChoice.SelectedIndex -eq 0 -and $employeeChoice.SelectedItem.Id -eq $employee.Id -and $interactionChoice.SelectedIndex -eq 0 -and $interactionChoice.SelectedItem.Id -eq $interaction.Id -and $vm.PackagePreview.Message -match '収録 12 セル') 'Preview button opens the moved single-interaction package with only its recorded employee'
 Select-PreviewItem $actionChoice 'start'
 Select-PreviewItem $reactionChoice 'normal'
 $firstImage=$previewImage.Source
 Assert ($firstImage.PixelWidth -eq $imageWidths['start/normal'] -and ($previewLines.Items.Speaker -join '|') -eq "客|発言前の描写|$($employee.Name)|発言後の描写" -and ($previewLines.Items.Text -join '|') -eq '客 1|地の文 1|従業員 1|描写 1') 'Preview displays the adopted image and first customer text in scene order'
 $variantChoice.SetCurrentValue([System.Windows.Controls.Primitives.Selector]::SelectedIndexProperty,1)
 Assert (($previewLines.Items.Text -join '|') -eq '客 2|地の文 2|従業員 2|描写 2') 'Second adopted text variant is available in the selector'
 $variantChoice.SetCurrentValue([System.Windows.Controls.Primitives.Selector]::SelectedIndexProperty,2)
 $roleChoice.SetCurrentValue([System.Windows.Controls.Primitives.Selector]::SelectedValueProperty,$true)
 Assert (($previewLines.Items.Speaker -join '|') -eq "プレイヤー|発言前の描写|$($employee.Name)|発言後の描写" -and ($previewLines.Items.Text -join '|') -eq 'プレイヤー 3|地の文 3|従業員 3|描写 3' -and [object]::ReferenceEquals($firstImage,$previewImage.Source)) 'Third variant in player role keeps the same image and changes the opening speaker and text'
 Select-PreviewItem $actionChoice 'match_partner'
 Select-PreviewItem $reactionChoice 'confused'
 $window.Dispatcher.Invoke([Action]{},[System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
 Assert ($variantChoice.Items.Count -eq 1 -and $variantChoice.SelectedIndex -eq 0 -and ($previewLines.Items.Speaker -join '|') -eq "$($employee.Name)|発言後の描写" -and ($previewLines.Items.Text -join '|') -eq '採用したセリフです。|採用した描写文です。' -and $previewImage.Source.PixelWidth -eq $imageWidths['match_partner/confused']) 'Changing cell resets the variant and skips blank lines in a legacy adoption'

 $previewPath.Text=Join-Path $allMoved 'manifest.json'
 $onClick.Invoke($loadPreview,@())
 Assert ($employeeChoice.Items.Count -eq 2 -and $interactionChoice.Items.Count -eq 2 -and $vm.PackagePreview.Message -match '収録 36 セル') 'Preview button opens the moved all-scope package'
 Select-PreviewItem $employeeChoice $secondEmployee.Id
 Select-PreviewItem $interactionChoice $secondInteraction.Id
 Select-PreviewItem $reactionChoice 'confused'
 $window.Dispatcher.Invoke([Action]{},[System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
 Assert ($actionChoice.Items.Count -eq 1 -and $actionChoice.SelectedIndex -eq 0 -and $actionChoice.SelectedItem.Id -eq 'move_intensely' -and $reactionChoice.SelectedIndex -ge 0 -and ($previewLines.Items.Text -join '|') -eq '補完した客のセリフ|補完したセリフ|補完した描写') 'Employee and interaction choices open the correct cell and only its populated text rows'
 $roleChoice.SetCurrentValue([System.Windows.Controls.Primitives.Selector]::SelectedValueProperty,$true)
 Assert (($previewLines.Items.Text -join '|') -eq '補完したセリフ|補完した描写') 'Blank player line is skipped without substituting the customer line'
 $brokenScene=$library.Scenes | Where-Object { $_.CharacterId -eq $secondEmployee.Id -and $_.InteractionId -eq $secondInteraction.Id -and $_.ReactionId -eq 'normal' }
 $brokenPreviewImage=Join-Path $allMoved $brokenScene.Variants[0].Image
 [IO.File]::Move($brokenPreviewImage,"$brokenPreviewImage.off")
 try {
  Select-PreviewItem $reactionChoice 'normal'
  Assert ($null -eq $previewImage.Source -and $previewLines.Items.Count -eq 0 -and $vm.PackagePreview.Message -match 'もう一人の従業員／別の交流／激しく動かす × 通常') 'Missing selected image clears the previous preview and names the affected cell'
 } finally { [IO.File]::Move("$brokenPreviewImage.off",$brokenPreviewImage) }
 $onClick.Invoke($loadPreview,@())
 Assert ($null -ne $previewImage.Source -and $vm.PackagePreview.Message -match '収録 36 セル') 'Reload after restoring an image recovers the preview'
 $previewPath.Text=Join-Path $moved 'manifest.json'
 $onClick.Invoke($loadPreview,@())
 Assert (-not $employeeChoice.IsEnabled -and $employeeChoice.Items.Count -eq 0 -and $null -eq $previewImage.Source -and $previewLines.Items.Count -eq 0 -and $vm.PackagePreview.Message -match '版1・版2はデモプレイ') 'Older manifests clear the preview and direct the user to demo play'

 $tabs.SelectedItem=$tabs.Items | Where-Object Header -eq 'デモプレイ'
 function Click-V3Demo([string]$caption){
  $panel.Measure([System.Windows.Size]::new(1450,1100)); $panel.Arrange([System.Windows.Rect]::new(0,0,1450,1100)); $panel.UpdateLayout()
  $window.Dispatcher.Invoke([Action]{},[System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
  $button=Find-ExportButton $panel $caption
  if($null -eq $button -or -not $button.IsEnabled){ throw "Unavailable button $caption" }
  $onClick.Invoke($button,@())
 }
 $vm.DemoPlay.ManifestPath=Join-Path $allMoved 'manifest.json'
 Click-V3Demo '読込'
 $demo=$vm.DemoPlay
 $demoRole=Find-PreviewElement $panel 'デモの相手役'
 $demoLines=Find-PreviewElement $panel 'デモの結果文章'
 Assert ($demo.CanStart -and $demo.Employees.Count -eq 2 -and $demo.Interactions.Count -eq 2 -and -not $demoRole.SelectedValue) 'WPF Demo opens the moved all-scope package and defaults to the customer role'
 Select-PreviewItem (Find-PreviewElement $panel 'デモの従業員') $secondEmployee.Id
 Select-PreviewItem (Find-PreviewElement $panel 'デモの交流') $secondInteraction.Id
 $demoRole.SetCurrentValue([System.Windows.Controls.Primitives.Selector]::SelectedValueProperty,$true)
 Click-V3Demo '開始'
 Click-V3Demo '激しく動かす（消費体力 2）'
 Assert (-not $demoRole.IsEnabled -and $demo.SelectedEmployee.Id -eq $secondEmployee.Id -and $demo.ResultReaction -eq '戸惑い' -and $demo.RemainingStamina -eq 3 -and ($demoLines.Items.Speaker -join '|') -eq "$($secondEmployee.Name)|発言後の描写" -and ($demoLines.Items.Text -join '|') -eq '補完したセリフ|補完した描写') 'WPF Demo locks the player role and skips the blank player line'
 Click-V3Demo '参加者を選び直す'
 $demoRole.SetCurrentValue([System.Windows.Controls.Primitives.Selector]::SelectedValueProperty,$false)
 Click-V3Demo '開始'
 Click-V3Demo '激しく動かす（消費体力 2）'
 Assert ($demo.ResultReaction -eq '戸惑い' -and $demo.RemainingStamina -eq 3 -and ($demoLines.Items.Text -join '|') -eq '補完した客のセリフ|補完したセリフ|補完した描写') 'Selecting the customer role shows its opening line with the same rule result'
} finally { $window.Close() }

$library.Scenes.RemoveAt(0)
$library.Scope.Cells.RemoveAt(0)
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($library) } 'Library mode rejects a cell missing from both scope and scenes'
$library=[PromptMatrixStudio.Services.GamePackageStorage]::Load($allMoved)
$library.Scenes[0].CharacterId=$customer.Id
$library.Scope.Cells[0].CharacterId=$customer.Id
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($library) } 'A customer cell cannot replace a required employee cell'

# Use a deterministic three-visit fixture to exercise every adopted variant in normal play.
$normalV3Cases=[Collections.Generic.List[object]]::new()
$normalSessionField=[PromptMatrixStudio.ViewModels.DemoPlayModel].GetField('normalSession',[Reflection.BindingFlags]'Instance,NonPublic')
function Read-NormalV3Turn($demo){
 $engine=$normalSessionField.GetValue($demo)
 $turn=$engine.History[$demo.TurnCount-1]
 @{
  character_id=$demo.SelectedEmployee.Id; interaction_type_id=$demo.SelectedInteraction.Id
  action_id=$turn.ActionId; reaction_id=$turn.Draw.ReactionId; candidate_id=$demo.ResultCandidateId
  width=$demo.ResultImage.PixelWidth; height=$demo.ResultImage.PixelHeight
  image_sha256=(Get-FileHash -LiteralPath $turn.Asset.ImagePath).Hash
  number=$demo.TurnCount; stamina=$demo.RemainingStamina; roll=$turn.Draw.Roll; seed=$engine.Seed
  end_reason=$turn.End.ToString()
  lines=@($demo.ResultLines | ForEach-Object { @{speaker=$_.Speaker; text=$_.Text} })
 }
}
function New-V3DemoFixture([string]$name,$manifest){
 $directory=Join-Path $RunDirectory $name
 New-Item -ItemType Directory -Force -Path $directory | Out-Null
 Copy-Item -LiteralPath (Join-Path $fullMoved 'images') -Destination $directory -Recurse
 $path=Join-Path $directory 'manifest.json'
 $manifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path -Encoding utf8
 return $path
}
$v3=Get-Content -LiteralPath $fullManifest -Raw | ConvertFrom-Json -AsHashtable
($v3.characters | Where-Object character_type -eq 'customer_or_player').preferred_feature_ids=@()
$threeTexts=($v3.scenes | Where-Object { $_.action_id -eq 'start' -and $_.reaction_id -eq 'normal' }).variants
$confusedCell=$v3.scenes | Where-Object { $_.action_id -eq 'match_partner' -and $_.reaction_id -eq 'confused' }
$confusedImage=$confusedCell.variants[0].image
$confusedCell.variants=@(foreach($variant in $threeTexts){
 $copy=$variant.Clone()
 $copy.id=[guid]::NewGuid().ToString('N')
 $copy.image=$confusedImage
 $copy
})
$extraAction=$v3.interaction_types[0].actions | Where-Object id -eq 'start'
$extraAction.id='move_intensely'; $extraAction.name='激しく動かす'
foreach($cell in (@($v3.scenes)+@($v3.scope.cells))){ if($cell.action_id -eq 'start'){ $cell.action_id='move_intensely' } }
foreach($rule in 0,1){
 $v3.rule_version=$rule
 $testManifest=New-V3DemoFixture "v3-normal-rule-$rule" $v3
 $seededDemo=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new([uint32]945)
 Assert ($seededDemo.TryLoad($testManifest) -and $seededDemo.AvailableActions.Count -eq 2) "WPF Demo accepts version 3 rule $rule and both supported actions"
 $seededDemo.IsPlayer=$rule -eq 1
 Assert ($seededDemo.TryStart()) "Start version 3 normal play with rule $rule"
 $engine=$normalSessionField.GetValue($seededDemo)
 $rolls=@(60,99,86)
 $action=$seededDemo.AvailableActions | Where-Object Id -eq 'match_partner'
 $case=@{
  folder="v3-normal-rule-$rule"; is_player=$seededDemo.IsPlayer; initial_seed=945; failed_turn=0
  customer_id=$seededDemo.SelectedCustomer.Id; actions=@($seededDemo.AvailableActions.Id)
  turns=[Collections.Generic.List[object]]::new(); use_canvas=$false
 }
 for($turnNumber=1;$turnNumber -le 3;$turnNumber++){
  if($rule -eq 1 -and $turnNumber -eq 2){
   $file=Join-Path (Split-Path $testManifest -Parent) $confusedImage
   [IO.File]::Move($file,"$file.off")
   try {
    Assert (-not $seededDemo.TryPlay($action) -and $seededDemo.TurnCount -eq 1 -and $seededDemo.RemainingStamina -eq 4 -and $engine.Seed -eq 2586880348 -and $engine.History.Count -eq 1 -and $seededDemo.ResultCandidateId -eq $confusedCell.variants[0].id -and $seededDemo.Message -match 'match_partner × confused') 'Missing image leaves the last committed version 3 turn intact'
   } finally { [IO.File]::Move("$file.off",$file) }
   $case.failed_turn=2
  }
  $speaker=if($rule -eq 1){ 'プレイヤー' }else{ '客' }
  Assert ($seededDemo.TryPlay($action) -and $engine.History[$turnNumber-1].Draw.Roll -eq $rolls[$turnNumber-1] -and $seededDemo.ResultReaction -eq '戸惑い' -and $seededDemo.TurnCount -eq $turnNumber -and $seededDemo.RemainingStamina -eq (5-$turnNumber) -and $seededDemo.ResultCandidateId -eq $confusedCell.variants[$turnNumber-1].id -and ($seededDemo.ResultLines.Text -join '|') -eq "$speaker $turnNumber|地の文 $turnNumber|従業員 $turnNumber|描写 $turnNumber") "Version 3 shows adopted variant $turnNumber in order for $speaker"
  if($WritePreviewOracle){ $case.turns.Add((Read-NormalV3Turn $seededDemo)) }
  Assert ($seededDemo.AdvanceResult()) "Read version 3 turn $turnNumber for $speaker"
 }
 Assert ($seededDemo.IsFinished -and $seededDemo.SessionStatus -match '手数上限' -and $seededDemo.ReplaySession() -and $seededDemo.TryPlay($action) -and $seededDemo.ResultCandidateId -eq $confusedCell.variants[0].id -and $seededDemo.ResultLines[0].Speaker -eq $speaker) "Replay resets version 3 variants and preserves the role for $speaker"
 if($WritePreviewOracle){$normalV3Cases.Add($case)}
}
$v3.rule_version=2
$unknownRule=New-V3DemoFixture 'v3-normal-unknown-rule' $v3
Assert (-not $seededDemo.TryLoad($unknownRule) -and -not $seededDemo.IsChoosing -and $seededDemo.Message -match 'ルール版') 'Version 3 rejects unsupported rule versions and clears the game'
$v3=Get-Content -LiteralPath $fullManifest -Raw | ConvertFrom-Json -AsHashtable
$v3.interaction_types[0].actions=@($v3.interaction_types[0].actions | Where-Object id -eq 'start')
$v3.scenes=@($v3.scenes | Where-Object action_id -eq 'start')
$v3.scope.cells=@($v3.scope.cells | Where-Object action_id -eq 'start')
$onlyPreview=New-V3DemoFixture 'v3-normal-no-supported-actions' $v3
Assert ($seededDemo.TryLoad($onlyPreview) -and -not $seededDemo.CanStart -and $seededDemo.AvailableActions.Count -eq 0 -and $seededDemo.SelectionStatus -match '判定規則がある行動がありません' -and $vm.PackagePreview.TryLoad($onlyPreview)) 'Version 3 with zero supported actions remains available for asset preview'
$v3=Get-Content -LiteralPath $fullManifest -Raw | ConvertFrom-Json -AsHashtable
$v3.characters=@($v3.characters | Where-Object character_type -eq 'employee')
$noCustomer=New-V3DemoFixture 'v3-normal-no-customer' $v3
Assert ($seededDemo.TryLoad($noCustomer) -and -not $seededDemo.CanStart -and $seededDemo.SelectionStatus -match '客、またはプレイヤーが不足' -and $vm.PackagePreview.TryLoad($noCustomer)) 'Version 3 without a customer remains available for asset preview'

if($WritePreviewOracle){
 foreach($folder in @('moved-interaction','moved-library','v3-normal-rule-1')){
  $caseDemo=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new()
  Assert ($caseDemo.TryLoad((Join-Path $RunDirectory "$folder/manifest.json"))) "Open $folder for normal play comparison"
  if($folder -eq 'moved-library'){
   $caseDemo.SelectedEmployee=$caseDemo.Employees | Where-Object Id -eq $secondEmployee.Id
   $caseDemo.SelectedInteraction=$caseDemo.Interactions | Where-Object Id -eq $secondInteraction.Id
   $caseDemo.IsPlayer=$true
  }
  if($folder -eq 'v3-normal-rule-1'){ $caseDemo.IsPlayer=$true }
  $case=@{
   folder=$folder; is_player=$caseDemo.IsPlayer; initial_seed=1077; failed_turn=0
   customer_id=$caseDemo.SelectedCustomer.Id; actions=@($caseDemo.AvailableActions.Id)
   turns=[Collections.Generic.List[object]]::new(); use_canvas=$true
  }
  Assert ($caseDemo.TryStart()) "Start $folder for normal play comparison"
  while($caseDemo.IsPlaying){
   Assert ($caseDemo.TryPlay($caseDemo.AvailableActions[0])) "Play $folder for normal play comparison"
   $case.turns.Add((Read-NormalV3Turn $caseDemo))
   Assert ($caseDemo.AdvanceResult()) "Read $folder for normal play comparison"
  }
  Assert ($caseDemo.IsFinished) "Finish $folder for normal play comparison"
  $normalV3Cases.Add($case)
 }
 @{cases=$normalV3Cases} | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $RunDirectory 'normal-v3-wpf-oracle.json') -Encoding utf8
 $packages=foreach($folder in @('moved-interaction','moved-library')){
  $directory=Join-Path $RunDirectory $folder
  $preview=[PromptMatrixStudio.ViewModels.PackagePreviewModel]::new()
  Assert ($preview.TryLoad((Join-Path $directory 'manifest.json'))) "Open $folder in WPF for cross-engine comparison"
  $package=[PromptMatrixStudio.Services.GamePackageStorage]::Load($directory)
  $rows=[Collections.Generic.List[object]]::new()
  for($employeeIndex=0;$employeeIndex -lt $preview.Employees.Count;$employeeIndex++){
   $preview.SelectedEmployeeIndex=$employeeIndex
   for($interactionIndex=0;$interactionIndex -lt $preview.Interactions.Count;$interactionIndex++){
    $preview.SelectedInteractionIndex=$interactionIndex
    for($actionIndex=0;$actionIndex -lt $preview.Actions.Count;$actionIndex++){
     $preview.SelectedActionIndex=$actionIndex
     for($reactionIndex=0;$reactionIndex -lt $preview.Reactions.Count;$reactionIndex++){
      $preview.SelectedReactionIndex=$reactionIndex
      $cell=[PromptMatrixStudio.Models.PackageCell]@{
       CharacterId=$preview.Employees[$employeeIndex].Id; InteractionId=$preview.Interactions[$interactionIndex].Id
       ActionId=$preview.Actions[$actionIndex].Id; ReactionId=$preview.Reactions[$reactionIndex].Id
      }
      $scene=$package.FindScene($cell)
      $imageFile=[PromptMatrixStudio.Services.GamePackageStorage]::ResolveImage($directory,$scene.Variants[0].Image)
      $hash=(Get-FileHash -LiteralPath $imageFile).Hash
      for($variantIndex=0;$variantIndex -lt $preview.VariantNames.Count;$variantIndex++){
       $preview.SelectedVariantIndex=$variantIndex
       foreach($isPlayer in @($false,$true)){
        $preview.IsPlayer=$isPlayer
        $rows.Add(@{
         character_id=$cell.CharacterId; interaction_type_id=$cell.InteractionId; action_id=$cell.ActionId; reaction_id=$cell.ReactionId
         candidate_id=$scene.Variants[$variantIndex].Id; variant_index=$variantIndex; is_player=$isPlayer
         width=$preview.Image.PixelWidth; height=$preview.Image.PixelHeight; image_sha256=$hash
         lines=@($preview.Lines | ForEach-Object { @{speaker=$_.Speaker; text=$_.Text} })
        })
       }
      }
     }
    }
   }
  }
  @{folder=$folder; mode=$package.Scope.Mode; scene_count=$package.Scenes.Count; rows=$rows}
 }
 @{packages=@($packages)} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $RunDirectory 'preview-wpf-oracle.json') -Encoding utf8
}

$report=[ordered]@{ configuration='Debug'; checks=$checks; count=$checks.Count; allPassed=$true; runDirectory=$RunDirectory }
[IO.File]::WriteAllText((Join-Path $RunDirectory 'verification-report.json'),($report|ConvertTo-Json -Depth 10))
$report | ConvertTo-Json -Depth 10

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
    $draft.Narration="描写 $i"
    $draft.ImagePrompt='PRIVATE_DRAFT_IMAGE_PROMPT'
    $text.TextDrafts.Add($draft)
   }
   Assert ($vm.ImageGallery.TryAdoptThreeDrafts()) 'Three complete text variants adopted for version 3'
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
 Assert (-not $vm.DataExport.TryPrepareInteraction($true) -and $vm.DataExport.InteractionInspection -match '行動開始（切り替え） × 通常：採用済みの日本語のセリフまたは描写文が不足') 'Missing text in a later variant names the cell and blocks publication'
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
Assert (-not $vm.DemoPlay.TryLoad($fullManifest) -and $vm.DemoPlay.Message -match '版3') 'Current demo gives a clear message for a version 3 package'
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
$library.Scenes.RemoveAt(0)
$library.Scope.Cells.RemoveAt(0)
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($library) } 'Library mode rejects a cell missing from both scope and scenes'
$library=[PromptMatrixStudio.Services.GamePackageStorage]::Load($allMoved)
$library.Scenes[0].CharacterId=$customer.Id
$library.Scope.Cells[0].CharacterId=$customer.Id
Expect-Rejected { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($library) } 'A customer cell cannot replace a required employee cell'

$report=[ordered]@{ configuration='Debug'; checks=$checks; count=$checks.Count; allPassed=$true; runDirectory=$RunDirectory }
[IO.File]::WriteAllText((Join-Path $RunDirectory 'verification-report.json'),($report|ConvertTo-Json -Depth 10))
$report | ConvertTo-Json -Depth 10

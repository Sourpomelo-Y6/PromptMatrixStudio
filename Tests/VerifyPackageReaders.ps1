param(
    [string]$UnityPath = 'C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe',
    [string]$RunDirectory,
    [switch]$FixtureOnly,
    [switch]$PlaytestMaterials
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$root = if ($RunDirectory) { $RunDirectory } else { Join-Path $repo ('TestResults/PackageReaders-' + [guid]::NewGuid().ToString('N')) }
& (Join-Path $PSScriptRoot 'PrepareUnityFixture.ps1') -RunDirectory $root | Out-Null
$sourceRoot = Join-Path $root 'normal-authoring'
New-Item -ItemType Directory -Force $sourceRoot | Out-Null
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $sourceRoot 'characters.json'))
$vm.AddCharacter.Execute($null)
$employee = $vm.SelectedCharacter
$employee.Name = '通常交流の担当'
$vm.FeatureList.AddFeature.Execute($null)
$feature = $vm.FeatureList.SelectedFeature
$feature.Name = '丁寧'
$employee.FeatureIds.Add($feature.Id)
$vm.AddCharacter.Execute($null)
$vm.SelectedCharacter.Name = '客A'
$vm.SelectedCharacter.CharacterType = 'customer_or_player'
$vm.AddCharacter.Execute($null)
$vm.SelectedCharacter.Name = '客B'
$vm.SelectedCharacter.CharacterType = 'customer_or_player'
$vm.SelectedCharacter.PreferredFeatureIds.Add($feature.Id)
$vm.SelectedCharacter = $employee
$vm.InteractionList.AddInteraction.Execute($null)
$interaction = $vm.InteractionList.SelectedInteraction
$interaction.Name = if ($PlaytestMaterials) { '客の手の動きに合わせる' } else { 'お茶を注ぐ' }
$store = [PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $sourceRoot 'generated'))
$export = $vm.DataExport
$export.OutputDirectory = Join-Path $root 'normal-exports'
function Assert-Export([bool]$condition, [string]$description) {
    if (-not $condition) { throw "${description}: $($export.Message)" }
}
Assert-Export (-not $export.TryPrepareNormalPlay($true) -and
    ([regex]::Matches($export.Message, '未採用です').Count -eq 4) -and
    -not (Test-Path -LiteralPath $export.OutputDirectory)) 'Unadopted cells prevent publication'

$expected = @{}
$dimensions = 2
Add-Type -AssemblyName System.Drawing
if ($PlaytestMaterials) {
    Write-Output 'Using the four playtest illustrations.'
    $referenceAssets = Join-Path $repo 'Docs/MaterialComparison/MossThreeReactions'
    $intenseAssets = Join-Path $repo 'Docs/MaterialComparison/NormalPlay'
    $reference = Get-Content -LiteralPath (Join-Path $referenceAssets 'manifest.json') -Raw | ConvertFrom-Json
    $intense = Get-Content -LiteralPath (Join-Path $intenseAssets 'scenes.json') -Raw | ConvertFrom-Json
}
foreach ($action in @('match_partner', 'move_intensely')) {
    foreach ($reaction in @('normal', 'confused')) {
        $vm.Matrix.SelectedCell = @($vm.Matrix.Cells | Where-Object { $_.Action.Id -eq $action -and $_.Reaction.Id -eq $reaction })[0]
        $candidate = $vm.Matrix.CaptureGenerationTarget()
        $name = "$action-$reaction"
        if ($PlaytestMaterials) {
            if ($action -eq 'match_partner') {
                $asset = ($reference.scenes | Where-Object reaction_id -eq $reaction).variants[0]
                $assetPath = Join-Path $referenceAssets $asset.image
                $dialogue = $asset.dialogue.ja
                $narration = $asset.narration.ja
            } else {
                $asset = $intense | Where-Object reaction_id -eq $reaction
                $assetPath = Join-Path $intenseAssets $asset.image
                $dialogue = $asset.dialogue
                $narration = $asset.narration
            }
            $store.SaveImage($candidate, [IO.File]::ReadAllBytes($assetPath))
            $sourceImage = [Drawing.Bitmap]::new($assetPath)
            try { $dimensions = $sourceImage.Width }
            finally { $sourceImage.Dispose() }
        } else {
            $dimensions++
            $image = [Drawing.Bitmap]::new($dimensions, 2)
            $memory = [IO.MemoryStream]::new()
            try {
                $paint = [Drawing.Graphics]::FromImage($image)
                try { $paint.Clear([Drawing.Color]::FromArgb(255, 40 + 24 * $dimensions, 120, 155)) }
                finally { $paint.Dispose() }
                $image.Save($memory, [Drawing.Imaging.ImageFormat]::Png)
                $store.SaveImage($candidate, $memory.ToArray())
            }
            finally { $memory.Dispose(); $image.Dispose() }
            $dialogue = "採用セリフ $name"
            $narration = "採用描写 $name"
        }
        $text = $vm.InteractionText.Current
        $text.Dialogues[0].Text = $dialogue
        $text.Narration = $narration
        $vm.ImageGallery.Refresh()
        Assert-Export ($vm.ImageGallery.TryAdopt()) "Adoption of $name"
        $expected[$name] = @{ candidate = $candidate.Id; dialogue = $text.Adoption.Dialogue; narration = $text.Adoption.Narration; width = $dimensions }
        $text.Dialogues[0].Text = "変更後のセリフ $name"
        $text.Narration = "変更後の描写 $name"
    }
}

Assert-Export ($export.TryPrepareNormalPlay($false) -and ([regex]::Matches($export.Message, '出力可能').Count -eq 4)) 'All four cells listed'
Assert-Export (-not (Test-Path -LiteralPath $export.OutputDirectory)) 'Inspection does not publish'
Assert-Export ($export.TryPrepareNormalPlay($true)) 'Four cells exported from the data export model'
$published = $export.LastExportDirectory
$manifestPath = Join-Path $published 'manifest.json'
$before = (Get-FileHash $manifestPath).Hash
$publishedImages = Get-ChildItem (Join-Path $published 'images') -File
$beforeImages = @($publishedImages | Get-FileHash | ForEach-Object Hash)
$lastAdoption = $vm.InteractionText.Current.Adoption
$lastNarration = $lastAdoption.Narration
$lastAdoption.Narration = ' '
Assert-Export (-not $export.TryPrepareNormalPlay($true) -and $export.Message.Contains('激しく動かす × 戸惑い') -and
    $export.Message.Contains('発言後の描写がありません')) 'Missing adopted text names the cell'
$lastAdoption.Narration = $lastNarration

$candidateImage = $store.ImagePath($candidate)
[IO.File]::Move($candidateImage, "$candidateImage.off")
Assert-Export (-not $export.TryPrepareNormalPlay($true) -and $export.Message.Contains('激しく動かす × 戸惑い')) 'Missing image names the cell'
[IO.File]::Move("$candidateImage.off", $candidateImage)
Assert-Export ($export.LastExportDirectory -eq $published -and (Get-FileHash $manifestPath).Hash -eq $before -and
    (@(Get-ChildItem $export.OutputDirectory -Force).Count -eq 1) -and
    -not (Compare-Object $beforeImages @($publishedImages | Get-FileHash | ForEach-Object Hash))) 'Failed exports preserve the previous package'

$export.IncludeMoveIntensely = $false
Assert-Export ($export.TryPrepareNormalPlay($true)) 'Single selected action exports both reactions'
[IO.Directory]::Move($export.LastExportDirectory, (Join-Path $root 'selected-action'))
[IO.Directory]::Move($published, (Join-Path $root 'ordered'))
[IO.Directory]::Move($sourceRoot, (Join-Path $root 'authoring-unavailable'))

$images = Join-Path $root 'ordered/images'
Assert-Export (@(Get-ChildItem -LiteralPath $images -File | Get-FileHash | Select-Object -ExpandProperty Hash -Unique).Count -eq 4) 'Four distinct exported images'
$package = Get-Content (Join-Path $root 'ordered/manifest.json') -Raw | ConvertFrom-Json -AsHashtable
Assert-Export ($package.schema_version -eq 2 -and $package.rule_version -eq 1 -and $package.scenes.Count -eq 4 -and
    @($package.scenes | ForEach-Object { $_.variants[0].image } | Select-Object -Unique).Count -eq 4) 'Exported version and image paths'
foreach ($scene in $package.scenes) {
    $fixture = $expected["$($scene.action_id)-$($scene.reaction_id)"]
    $variant = $scene.variants[0]
    $imagePath = Join-Path (Join-Path $root 'ordered') $variant.image
    $image = [Drawing.Bitmap]::new($imagePath)
    try {
        Assert-Export ($scene.character_id -ceq $employee.Id -and $scene.interaction_type_id -ceq $interaction.Id -and
            $variant.id -ceq $fixture.candidate -and $variant.dialogue.ja -ceq $fixture.dialogue -and
            $variant.narration.ja -ceq $fixture.narration -and $image.Width -eq $fixture.width) 'Moved data matches original adoption'
    }
    finally { $image.Dispose() }
}

$reader = [PromptMatrixStudio.Services.GamePackageStorage]
$cases = [Collections.Generic.List[object]]::new()
function Read-WpfPackage([string]$name, $source, [string]$expectedError) {
    $folder = Join-Path $root $name
    if ($null -ne $source) {
        New-Item -ItemType Directory -Force $folder | Out-Null
        Copy-Item -LiteralPath $images -Destination $folder -Recurse
        $source | ConvertTo-Json -Depth 20 | Set-Content (Join-Path $folder 'manifest.json') -Encoding utf8
    }
    if ($expectedError) {
        try { $null = $reader::Load($folder) }
        catch {
            if ($_.Exception.GetBaseException().Message.Contains($expectedError)) {
                $cases.Add(@{name = $name; error = $expectedError})
                return
            }
            throw
        }
        throw "$name was accepted despite invalid data"
    }
    $loaded = $reader::Load($folder)
    $expected = if ($null -eq $source) {
        Get-Content (Join-Path $folder 'manifest.json') -Raw | ConvertFrom-Json -AsHashtable
    } else { $source }
    if ($loaded.SchemaVersion -ne $expected.schema_version -or $loaded.Scenes.Count -ne $expected.scenes.Count) {
        throw "$name returned an unexpected version or cell count"
    }
    $cells = foreach ($fixture in $expected.scenes) {
        $key = [PromptMatrixStudio.Models.PackageCell]@{
            CharacterId = $fixture.character_id
            InteractionId = $fixture.interaction_type_id
            ActionId = $fixture.action_id
            ReactionId = $fixture.reaction_id
        }
        $variant = $loaded.FindScene($key).Variants[0]
        $target = $fixture.variants[0]
        if ($variant.Id -cne $target.id -or $variant.Image -cne $target.image -or
            $variant.Dialogue['ja'] -cne $target.dialogue.ja -or $variant.Narration['ja'] -cne $target.narration.ja) {
            throw "$name returned unexpected content for $($fixture.action_id)/$($fixture.reaction_id)"
        }
        @{
            character_id = $key.CharacterId; interaction_type_id = $key.InteractionId
            action_id = $key.ActionId; reaction_id = $key.ReactionId
            candidate_id = $variant.Id; dialogue = $variant.Dialogue['ja']; narration = $variant.Narration['ja']
            image = $variant.Image; image_sha256 = (Get-FileHash (Join-Path $folder $variant.Image)).Hash
        }
    }
    $cases.Add(@{name = $name; version = $loaded.SchemaVersion; cells = @($cells)})
}
function Copy-ReaderFixture { $package | ConvertTo-Json -Depth 20 | ConvertFrom-Json -AsHashtable }

Read-WpfPackage 'moved-package' $null
Read-WpfPackage 'ordered' $null
$selected = Get-Content (Join-Path $root 'selected-action/manifest.json') -Raw | ConvertFrom-Json -AsHashtable
Assert-Export ($selected.scenes.Count -eq 2 -and $selected.interaction_types[0].actions.Count -eq 1 -and
    @($selected.scenes | Where-Object action_id -ne 'match_partner').Count -eq 0) 'Selected package contains only the requested action'
Read-WpfPackage 'selected-action' $null
$fixture = Copy-ReaderFixture
[array]::Reverse($fixture.scenes)
$fixture.scope.cells = @($fixture.scope.cells[2], $fixture.scope.cells[0], $fixture.scope.cells[3], $fixture.scope.cells[1])
Read-WpfPackage 'reordered' $fixture
$fixture = Copy-ReaderFixture
$fixture.scenes = @($fixture.scenes[0..2])
$fixture.scope.cells = @($fixture.scope.cells[0..2])
Read-WpfPackage 'partial' $fixture

$fixture = Copy-ReaderFixture
$fixture.scope.cells[3] = $fixture.scope.cells[2]
Read-WpfPackage 'duplicate-scope' $fixture '重複'
$fixture = Copy-ReaderFixture
$fixture.scenes[3] = $fixture.scenes[2]
Read-WpfPackage 'duplicate-scene' $fixture '重複'
$fixture = Copy-ReaderFixture
$fixture.scenes = @($fixture.scenes[0..2])
Read-WpfPackage 'missing-scene' $fixture '一致しません'
$fixture = Copy-ReaderFixture
$fixture.interaction_types[0].actions = @($fixture.interaction_types[0].actions | Where-Object id -ne 'move_intensely')
Read-WpfPackage 'unknown-action' $fixture 'セルの交流・行動・反応'
$fixture = Copy-ReaderFixture
$fixture.schema_version = 99
Read-WpfPackage 'unknown-version' $fixture '未対応の版'
$fixture = Copy-ReaderFixture
$fixture.rule_version = 99
Read-WpfPackage 'unknown-rule' $fixture 'ルール版'
$fixture = Copy-ReaderFixture
$fixture.scenes[0].variants[0].image = '../outside.png'
Read-WpfPackage 'outside-image' $fixture '画像パス'
@{cases = $cases} | ConvertTo-Json -Depth 20 | Set-Content (Join-Path $root 'reader-suite.json') -Encoding utf8

Copy-Item (Join-Path $PSScriptRoot 'NormalPlayCases.json') $root
& (Join-Path $PSScriptRoot 'VerifyNormalPlay.ps1') -Root $root
& (Join-Path $PSScriptRoot 'VerifyNormalDemo.ps1') -Root $root
& (Join-Path $PSScriptRoot 'VerifyIndependentExport.ps1') -RunDirectory (Join-Path $root 'independent')
if ($FixtureOnly) { return }
$env:PROMPT_MATRIX_READER_FIXTURES = $root
$project = Join-Path $repo 'UnityGame'
$log = Join-Path $root 'unity-reader.log'
Write-Output "Package reader fixtures: $root"
try {
    $process = Start-Process -FilePath $UnityPath -WindowStyle Hidden -PassThru -ArgumentList @(
        '-batchmode', '-nographics', '-quit', '-projectPath', ('"' + $project + '"'),
        '-executeMethod', 'PromptMatrixGame.Editor.ProjectSetup.VerifyPackageReaders', '-logFile', ('"' + $log + '"'))
    if (-not $process.WaitForExit(600000)) { throw "Unity reader verification timed out. See $log" }
    if ($process.ExitCode -ne 0 -or -not (Select-String -LiteralPath $log -SimpleMatch "PROMPT_MATRIX_READER_OK: $($cases.Count)")) {
        throw "Unity reader verification failed. See $log"
    }
    if (-not (Select-String -LiteralPath $log -SimpleMatch 'PROMPT_MATRIX_NORMAL_PLAY_OK')) {
        throw "Unity normal play verification failed. See $log"
    }
    if (-not (Select-String -LiteralPath $log -SimpleMatch 'PROMPT_MATRIX_INDEPENDENT_OK')) {
        throw "Unity independent text verification failed. See $log"
    }
    Write-Output "WPF and Unity Editor passed $($cases.Count) shared package reader cases and the normal play scenarios."
}
finally { Remove-Item Env:PROMPT_MATRIX_READER_FIXTURES }

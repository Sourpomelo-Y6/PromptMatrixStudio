param([string]$UnityPath = 'C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$root = Join-Path $repo ('TestResults/PackageReaders-' + [guid]::NewGuid().ToString('N'))
& (Join-Path $PSScriptRoot 'PrepareUnityFixture.ps1') -RunDirectory $root | Out-Null
$version1 = Get-Content (Join-Path $root 'moved-package/manifest.json') -Raw
$package = $version1 | ConvertFrom-Json -AsHashtable
$originalScene = $package.scenes[0]
$package.schema_version = 2
$package.rule_version = 1
$package.scenes = @()
$package.scope.cells = @()
$images = Join-Path $root 'ordered/images'
New-Item -ItemType Directory -Force $images | Out-Null
Add-Type -AssemblyName System.Drawing
foreach ($action in @('match_partner', 'move_intensely')) {
    foreach ($reaction in @('normal', 'confused')) {
        $name = "$action-$reaction"
        $cell = [ordered]@{
            character_id = $originalScene.character_id
            interaction_type_id = $originalScene.interaction_type_id
            action_id = $action
            reaction_id = $reaction
        }
        $variant = [ordered]@{
            id = $name
            image = "images/$name.png"
            dialogue = @{ja = "セリフ $name"}
            narration = @{ja = "描写 $name"}
        }
        $scene = [ordered]@{}
        foreach ($field in $cell.Keys) { $scene[$field] = $cell[$field] }
        $scene.variants = @($variant)
        $package.scope.cells += $cell
        $package.scenes += $scene
        $image = [Drawing.Bitmap]::new(2 + $package.scenes.Count, 2)
        try { $image.Save((Join-Path $images "$name.png"), [Drawing.Imaging.ImageFormat]::Png) }
        finally { $image.Dispose() }
    }
}

$reader = [PromptMatrixStudio.Services.GamePackageStorage]
$cases = [Collections.Generic.List[object]]::new()
function Read-WpfPackage([string]$name, $source, [string]$expectedError) {
    $folder = Join-Path $root $name
    if ($null -ne $source) {
        New-Item -ItemType Directory -Force $folder | Out-Null
        if ($name -ne 'ordered') { Copy-Item -LiteralPath $images -Destination $folder -Recurse }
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
    $expected = if ($null -eq $source) { $version1 | ConvertFrom-Json -AsHashtable } else { $source }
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
Read-WpfPackage 'ordered' $package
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
    Write-Output "WPF and Unity Editor passed $($cases.Count) shared package reader cases."
}
finally { Remove-Item Env:PROMPT_MATRIX_READER_FIXTURES }

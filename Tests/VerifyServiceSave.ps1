param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$RunDirectory,
    [Parameter(Mandatory)][string]$PackageDirectory
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $RunDirectory 'service-restart-saves'
$manifest = Join-Path $PackageDirectory 'manifest.json'
function Invoke-SaveStage([string]$Stage, [string]$SaveDirectory, [string]$ManifestPath) {
    $label = if ($Stage -eq 'corrupt' -and $SaveDirectory -like '*service-v4-invalid') { 'v4-corrupt' } else { $Stage }
    $log = Join-Path $RunDirectory "service-save-$label.log"
    $report = Join-Path $RunDirectory "service-save-$label.json"
    $process = Start-Process -FilePath $Executable -WindowStyle Hidden -PassThru -ArgumentList @(
        '--manifest', ('"' + $ManifestPath + '"'), '--service-save-root', ('"' + $SaveDirectory + '"'),
        '--service-save-stage', $Stage, '--service-save-report', ('"' + $report + '"'), '-logFile', ('"' + $log + '"'))
    if (-not $process.WaitForExit(90000)) {
        Stop-Process -Id $process.Id
        throw "Timed out during service save stage $Stage. See $log"
    }
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $report)) {
        throw "Service save stage $Stage failed. See $log"
    }
    $data = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if (-not $data.allPassed) { throw "Save stage $Stage failed" }
    return $data.checks.Count
}

$checks = Invoke-SaveStage 'first' $root $manifest
$files = @(Get-ChildItem -LiteralPath $root -Filter '*.json' -File)
if ($files.Count -ne 1) { throw 'Expected one committed service save file' }
$save = $files[0]
$cancelRoot = Join-Path $RunDirectory 'service-cancel-saves'
New-Item -ItemType Directory -Path $cancelRoot | Out-Null
Copy-Item -LiteralPath $save.FullName -Destination $cancelRoot
Set-Content -LiteralPath ($save.FullName + '.interrupted.tmp') -Value '{incomplete'
$checks += Invoke-SaveStage 'second' $root $manifest
$moved = Join-Path $RunDirectory 'moved-service-package'
Copy-Item -LiteralPath $PackageDirectory -Destination $moved -Recurse
$movedManifest = Join-Path $moved 'manifest.json'
$checks += Invoke-SaveStage 'resume' $root $movedManifest
# A fully written next generation has no effect before it replaces the committed file.
Copy-Item -LiteralPath $save.FullName -Destination (Join-Path $cancelRoot ($save.Name + '.before-replace.tmp'))
$checks += Invoke-SaveStage 'cancel' $cancelRoot $manifest
$checks += Invoke-SaveStage 'resume-cancel' $cancelRoot $manifest
$original = (Get-FileHash -LiteralPath $save.FullName).Hash
[IO.File]::AppendAllText($movedManifest, [Environment]::NewLine)
$checks += Invoke-SaveStage 'different' $root $movedManifest
if ((Get-FileHash -LiteralPath $save.FullName).Hash -ne $original) { throw 'Different manifest changed the original save' }

$broken = Join-Path $cancelRoot $save.Name
Set-Content -LiteralPath $broken -Value '{broken'
$brokenHash = (Get-FileHash -LiteralPath $broken).Hash
$checks += Invoke-SaveStage 'corrupt' $cancelRoot $manifest
if ((Get-FileHash -LiteralPath $broken).Hash -ne $brokenHash) { throw 'Broken save was overwritten' }
# Independent text: keep the player first to verify that only guests are seated.
$v4 = Join-Path $RunDirectory 'service-v4'
Copy-Item -LiteralPath (Join-Path $RunDirectory 'normal/independent/single') -Destination $v4 -Recurse
$v4Manifest = Join-Path $v4 'manifest.json'
$package = Get-Content $v4Manifest -Raw | ConvertFrom-Json
$package.characters = @($package.characters | Where-Object partner_role -eq 'player') + @($package.characters | Where-Object partner_role -ne 'player')
$guestId = ($package.characters | Where-Object name -eq 'guest').character_id
foreach ($row in $package.partner_dialogues) { $row.character_id = $guestId }
$package.interaction_types[0].actions[0].name = '相手に合わせる'
$package | ConvertTo-Json -Depth 20 | Set-Content $v4Manifest
$v4Root = Join-Path $RunDirectory 'service-v4-saves'
$checks += Invoke-SaveStage 'v4-seat' $v4Root $v4Manifest
$v4Save = (Get-ChildItem -LiteralPath $v4Root -Filter '*.json' -File).FullName
$initial = Get-Content $v4Save -Raw | ConvertFrom-Json
if ($initial.package_version -ne 4 -or $initial.format_version -ne 2 -or !$initial.occupied) { throw 'Missing active seat' }
foreach ($stage in 'result','read','final','checkout','settle','cancel','resume') {
    $checks += Invoke-SaveStage "v4-$stage" $v4Root $v4Manifest
    $state = Get-Content $v4Save -Raw | ConvertFrom-Json
    if ($stage -in 'result','read','final','checkout' -and $state.active[0].id -ne $initial.active[0].id) { throw 'Visit ID changed' }
    if ($stage -eq 'result') {
        $badRoot = Join-Path $RunDirectory 'service-v4-invalid'
        New-Item -ItemType Directory -Path $badRoot | Out-Null
        $badPath = Join-Path $badRoot (Split-Path $v4Save -Leaf)
        $state.active[0].turns[0].candidate = 'unknown-candidate'
        $state | ConvertTo-Json -Depth 20 | Set-Content $badPath
        $hash = (Get-FileHash -LiteralPath $badPath).Hash
        $checks += Invoke-SaveStage 'corrupt' $badRoot $v4Manifest
        if ((Get-FileHash -LiteralPath $badPath).Hash -ne $hash) { throw 'Invalid active save was changed' }
        $relocated = Join-Path $RunDirectory 'service-v4-relocated'
        Copy-Item -LiteralPath $v4 -Destination $relocated -Recurse
        $v4Manifest = Join-Path $relocated 'manifest.json'
    }
    if ($stage -eq 'settle' -and ($state.occupied -or $state.receipts[0].id -ne $initial.active[0].id)) { throw 'Non-atomic checkout' }
}
return $checks

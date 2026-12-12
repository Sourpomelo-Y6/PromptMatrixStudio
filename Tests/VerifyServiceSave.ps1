param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$RunDirectory,
    [Parameter(Mandatory)][string]$PackageDirectory
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $RunDirectory 'service-restart-saves'
$manifest = Join-Path $PackageDirectory 'manifest.json'
function Invoke-SaveStage([string]$Stage, [string]$SaveDirectory, [string]$ManifestPath) {
    $log = Join-Path $RunDirectory "service-save-$Stage.log"
    $report = Join-Path $RunDirectory "service-save-$Stage.json"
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
return $checks

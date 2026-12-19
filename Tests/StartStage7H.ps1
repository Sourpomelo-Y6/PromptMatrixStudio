#requires -Version 7.0
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$Id,
      [Parameter(Mandatory)][ValidateSet('A','B','C','D','E')][string]$Case,
      [ValidatePattern('^[a-f0-9]{12}$')][string]$Resume,[switch]$Smoke)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$root="$results/H1-$Id"
$summary=Get-Content "$root/summary.json" -Raw | ConvertFrom-Json
$exe="$results/UnityBuild/Latest/PromptMatrixGame.exe"
$hash=$summary.manifest
if ($hash -notmatch '^[a-f0-9]{64}$' -or (Get-FileHash $exe).Hash -ne $summary.player) { throw 'Prepare the fixture again' }
if (!$Resume) {
    $Resume=[guid]::NewGuid().ToString('N').Substring(0,12)
    $dir="$root/play-$Case-$Resume"
    New-Item -ItemType Directory $dir | Out-Null
    Copy-Item -LiteralPath "$root/$Case/package" -Destination "$dir/package" -Recurse
    if ($Case -in 'C','D','E') {
        Copy-Item -LiteralPath "$root/$Case/$hash.json" -Destination "$dir/$hash.json"
    }
}
$dir="$root/play-$Case-$Resume"
if ((Get-FileHash "$dir/package/manifest.json").Hash -ne $hash) { throw 'Manifest changed' }
Write-Host "Case $Case -Resume $Resume"
$tag=[guid]::NewGuid().ToString('N')
$report="$dir/$tag.json"
$options=@('-screen-fullscreen','0','-screen-width','1600','-screen-height','900',
    '--service-save-stage','g6-h1-play','--service-save-root',('"' + $dir + '"'),
    '--service-save-report',('"' + $report + '"'),'-logFile',('"' + "$dir/$tag.log" + '"'))
$window=if ($Smoke) {'Hidden'} else {'Normal'}
$player=Start-Process -FilePath $exe -WindowStyle $window -PassThru -ArgumentList $options
try {
    for ($i=0;$i -lt 180 -and !(Test-Path $report) -and !$player.HasExited;$i++) { Start-Sleep -Milliseconds 500 }
    Start-Sleep -Milliseconds 900
    if ($player.HasExited -or !(Get-Content $report -Raw | ConvertFrom-Json).allPassed) { throw "Startup failed $dir/$tag.log" }
    "Ready $dir"
} finally {
    if ($Smoke -and !$player.HasExited) {
        if (!$player.CloseMainWindow() -or !$player.WaitForExit(5000)) { Stop-Process -Id $player.Id }
    }
}

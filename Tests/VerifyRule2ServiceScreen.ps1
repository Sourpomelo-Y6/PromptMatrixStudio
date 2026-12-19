#requires -Version 7.0
# Use the generated hearts-full fixture from VerifyUnityRule2.ps1.
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId,
    [ValidateSet('1600x900','1024x768','1280x720','1400x900','1920x1080')][string]$Size='1600x900')
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) 'TestResults'
$exe=Join-Path $results 'UnityBuild/Latest/PromptMatrixGame.exe'
$run=Join-Path $results ('G6-'+[guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory $run | Out-Null
Write-Host $run
Copy-Item -LiteralPath "$results/UnityRule2-$RunId/hearts-full" -Destination "$run/package" -Recurse
$manifest="$run/package/manifest.json"
$data=Get-Content $manifest -Raw | ConvertFrom-Json
$data.characters[2].name='田中'
$data.features[0].name='お茶好き'
$data | ConvertTo-Json -Depth 30 | Set-Content $manifest -Encoding utf8NoBOM
$width,$height=$Size.Split('x')
$checks=0
foreach ($stage in 'start','read','pay','manual') {
    $report="$run/$stage.json"
    $player=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
        '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
        '--service-save-stage',"g6-$stage",'--service-save-root',('"' + $run + '"'),
        '--service-save-report',('"' + $report + '"'),'-logFile',('"' + "$run/$stage.log" + '"'))
    if (!$player.WaitForExit(90000)) { Stop-Process -Id $player.Id; throw "Timeout $stage" }
    if ($player.ExitCode -ne 0) {
        Select-String -Path "$run/$stage.log" -Pattern 'Exception:|Error:' | Select-Object -First 4 | Out-Host
        throw "See $run/$stage.log"
    }
    $result=Get-Content $report -Raw | ConvertFrom-Json
    if (!$result.allPassed -or !$result.checks.Count) { throw $stage }
    $checks+=$result.checks.Count
}
Add-Type -AssemblyName System.Drawing
$shots=@(Get-ChildItem $run -Filter '*.png')
if ($shots.Count -ne 10) { throw 'Missing screenshot' }
foreach ($png in $shots) {
    $image=[Drawing.Image]::FromFile($png.FullName)
    try {
        if ($image.Width -ne $width -or $image.Height -ne $height) { throw "Size $png" }
        $colors=[Collections.Generic.HashSet[int]]::new()
        for ($x=10;$x -lt $width;$x+=30) {
            for ($y=10;$y -lt $height;$y+=30) { [void]$colors.Add($image.GetPixel($x,$y).ToArgb()) }
        }
        if ($colors.Count -lt 12) { throw "Blank screenshot $png" }
    }
    finally { $image.Dispose() }
}
$hash=(Get-FileHash -LiteralPath $manifest).Hash
$save=Get-Content "$run/$($hash.ToLowerInvariant()).json" -Raw | ConvertFrom-Json
if ($save.format_version -ne 3 -or $save.generation -ne 20 -or $save.active.Count -ne 0 -or
    ($save.receipts.satisfaction -join ',') -ne '96,-1,39' -or ($save.receipts.fee -join ',') -ne '700,0,80') {
    throw 'Unexpected persisted checkout after UI operations'
}
"Passed $checks checks, $($shots.Count) screenshots at $Size"

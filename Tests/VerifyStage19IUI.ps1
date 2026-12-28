#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^19HBuild-[a-f0-9]{32}$')][string]$Build,[ValidatePattern('^8D-[0-9a-f]{32}$')][string]$Fixture='8D-8308db6284b84ab48cc5500367fa406b',
    [ValidatePattern('^19H-[a-f0-9]{12}$')][string]$Personality='19H-7c3e9e40696d')
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe="$results/$Build/Player/Probe.exe"
$root=New-Item -ItemType Directory "$results/19I-ui-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $root.FullName
foreach($stage in 'h19-solo','h19-legacy'){
    $run=New-Item -ItemType Directory "$root/$stage"
    $manifest=if($stage -eq 'h19-solo'){"$results/$Personality/package/manifest.json"}else{"$results/$Fixture/multi/manifest.json"}
    $width=1280
    $height=720
    $size='1280x720'
    $log="$run/$stage.log"
    $p=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
        '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
        '--manifest',('"'+$manifest+'"'),'--service-save-root',('"'+$run+'"'),
        '--service-save-stage',$stage,'-logFile',('"'+$log+'"'))
    if(!$p.WaitForExit(300000)){Stop-Process -Id $p.Id;throw "Timed out: $log"}
    if($p.ExitCode -or !(Test-Path "$run/$stage.txt") -or (Select-String -Path $log -Pattern 'Exception:|Assertion failed')){
        Select-String -Path $log -Pattern 'Exception:|Assertion failed' | Select-Object -Last 5
        throw "See $log"
    }
    $report=Get-Content "$run/$stage.txt" -Raw
    if(!$report.StartsWith($size)){throw $report}
    Write-Host "$stage $report"
}

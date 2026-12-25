#requires -Version 7.4
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$run=New-Item -ItemType Directory "$results/12I-regression-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
$legacy=@{"10D"="9F-7a3476a2c3c3";"10E"="10D-ebe6d55f520b46a3b90b2dea77b98298";"10F"="10E-20971a55188f4856accb7b072be72175"}
# Isolate Add-Type assemblies. Older floor-only checks have no explicit compiler options.
$command=@'
$ErrorActionPreference='Stop'
$PSDefaultParameterValues['Add-Type:CompilerOptions']='/define:DEBUG'
if ($args.Count -eq 2) { & $args[0] -LegacyRun $args[1] } else { & $args[0] }
'@
foreach($stage in '8C','8D','8E','9C','9D','9E','10C','10D','10E','10F','10H','11C','11D','11E','11F','11HBalance','12B','12C','12D','12E','12F','12G'){
    $arguments=@("$PSScriptRoot/VerifyStage$stage.ps1")
    if ($legacy.ContainsKey($stage)) { $arguments+=$legacy[$stage] }
    pwsh -NoProfile -CommandWithArgs $command @arguments *> "$run/$stage.log"
    if ($LASTEXITCODE -ne 0 -or !(Test-Path "$run/$stage.log") -or !(Get-Item "$run/$stage.log").Length) {
        Get-Content "$run/$stage.log"
        throw "Failed $stage"
    }
    Add-Content "$run/results.txt" "PASS $stage"
    Write-Host "PASS $stage"
}

#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$runtime = "$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run = New-Item -ItemType Directory "$repo/TestResults/8D-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -Path "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs",
    "$runtime/NormalPlaySessionV3.cs","$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$PSScriptRoot/ManualFloorSaveChecks.cs"
[ManualFloorSaveChecks]::Run($run.FullName)

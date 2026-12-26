#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$runtime = Join-Path (Split-Path $PSScriptRoot -Parent) 'UnityGame/Assets/PromptMatrixGame/Runtime'
Add-Type -Path "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs",
    "$runtime/NormalPlaySessionV3.cs","$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs","$PSScriptRoot/ManualFloorChecks.cs"
[ManualFloorChecks]::Run()

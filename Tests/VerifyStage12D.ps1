#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/12D-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$PSScriptRoot/WorkScheduleChecks.cs",
    "$runtime/ArrivalPlan.cs","$PSScriptRoot/ArrivalChecks.cs","$PSScriptRoot/ShiftFloorChecks.cs"
[ArrivalChecks]::Run($run.FullName) | Tee-Object -FilePath "$run/arrivals.txt"
[WorkScheduleChecks]::Run() | Tee-Object -FilePath "$run/shifts.txt"
[ShiftFloorChecks]::Run() | Tee-Object -FilePath "$run/summary.txt"

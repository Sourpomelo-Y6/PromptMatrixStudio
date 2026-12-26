#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/10C-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs",
    "$runtime/NormalPlaySessionV3.cs","$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs",
    "$runtime/FloorStorage.cs","$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$PSScriptRoot/ServiceRecordsChecks.cs"
[ServiceRecordsChecks]::Run() | Tee-Object -FilePath "$run/summary.txt"

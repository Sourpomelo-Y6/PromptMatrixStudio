#requires -Version 7.0
param([switch]$CapOnly)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/18B-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs","$runtime/CampaignDay.cs","$PSScriptRoot/CampaignChecks.cs","$PSScriptRoot/GoalTrials.cs",
    "$PSScriptRoot/EquipmentLedgerChecks.cs","$PSScriptRoot/ArrivalChecks.cs",
    "$PSScriptRoot/DailyFinanceChecks.cs","$PSScriptRoot/StaffingAdviceChecks.cs"
[GoalTrials]::CheckCap() | Tee-Object -FilePath "$run/cap.txt"
if ($CapOnly) { return }
[GoalTrials]::Run($run.FullName) | Tee-Object -FilePath "$run/summary.txt"

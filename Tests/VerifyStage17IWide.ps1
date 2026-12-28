#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/17I-wide-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs","$runtime/CampaignDay.cs","$PSScriptRoot/CampaignChecks.cs","$PSScriptRoot/CampaignFloorChecks.cs",
    "$PSScriptRoot/EquipmentLedgerChecks.cs","$PSScriptRoot/ArrivalChecks.cs",
    "$PSScriptRoot/DailyFinanceChecks.cs","$PSScriptRoot/StaffingAdviceChecks.cs"
[CampaignFloorChecks]::Endurance($run.FullName) | Tee-Object -FilePath "$run/summary.txt"

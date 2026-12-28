#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage='19G'
$run=New-Item -ItemType Directory "$repo/TestResults/$stage-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG','/langversion:9.0' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessGoals.cs","$runtime/GoalSession.cs","$runtime/GoalSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs",
    "$PSScriptRoot/PersonalityAnalysisChecks.cs","$PSScriptRoot/PersonalitySaveChecks.cs","$PSScriptRoot/PersonalityChecks.cs","$PSScriptRoot/GoalSaveChecks.cs","$PSScriptRoot/TrainingSaveChecks.cs","$PSScriptRoot/CustomerSaveChecks.cs",
    "$runtime/BusinessLongRun.cs","$PSScriptRoot/CampaignSaveChecks.cs","$PSScriptRoot/ArrivalSaveChecks.cs"
[TrainingSaveChecks]::VerifyAnalysis19($run.FullName) | Tee-Object -FilePath "$run/summary.txt"

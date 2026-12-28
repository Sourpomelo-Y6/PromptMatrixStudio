#requires -Version 7.0

$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/19I-wide-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG','/langversion:9.0' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs","$runtime/CampaignDay.cs","$PSScriptRoot/CampaignChecks.cs","$PSScriptRoot/GoalTrials.cs","$runtime/BusinessGoals.cs","$runtime/GoalSession.cs","$runtime/GoalSave.cs","$PSScriptRoot/GoalStrategyChecks.cs","$PSScriptRoot/BusinessGoalChecks.cs",
    "$PSScriptRoot/EquipmentLedgerChecks.cs","$PSScriptRoot/ArrivalChecks.cs",
    "$PSScriptRoot/DailyFinanceChecks.cs","$PSScriptRoot/StaffingAdviceChecks.cs"
foreach($name in 'neutral','mixed','rotate'){
    $case=New-Item -ItemType Directory "$run/$name"
    [GoalStrategyChecks]::Run19($case.FullName,$name) | Tee-Object -FilePath "$case/summary.txt"
}

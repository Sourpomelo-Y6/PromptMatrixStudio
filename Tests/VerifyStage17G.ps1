#requires -Version 7.0
param([switch]$Regression)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/17G-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs",
    "$PSScriptRoot/TrainingSaveChecks.cs","$PSScriptRoot/CustomerSaveChecks.cs",
    "$runtime/BusinessLongRun.cs","$PSScriptRoot/CampaignSaveChecks.cs","$PSScriptRoot/CampaignAnalysisChecks.cs",
    "$PSScriptRoot/PolicyAnalysisChecks.cs","$PSScriptRoot/TrainingAnalysisChecks.cs","$PSScriptRoot/InvestmentReviewChecks.cs"
[TrainingSaveChecks]::RunAnalysis($run.FullName) | Tee-Object -FilePath "$run/summary.txt"
if($Regression){
    & {
        [PolicyAnalysisChecks]::Run((New-Item -ItemType Directory "$run/policy").FullName)
        [TrainingAnalysisChecks]::Run((New-Item -ItemType Directory "$run/training").FullName)
        [InvestmentReviewChecks]::Run((New-Item -ItemType Directory "$run/investment").FullName)
    } | Tee-Object -FilePath "$run/regression.txt"
}

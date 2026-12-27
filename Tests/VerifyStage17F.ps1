#requires -Version 7.0
param([switch]$Long,[switch]$Legacy)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/17F-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs",
    "$PSScriptRoot/TrainingSaveChecks.cs","$PSScriptRoot/CustomerSaveChecks.cs",
    "$runtime/BusinessLongRun.cs","$PSScriptRoot/CampaignSaveChecks.cs","$PSScriptRoot/ArrivalSaveChecks.cs"
& {
    if($Legacy){
        [ArrivalSaveChecks]::Run($run.FullName)
        [TrainingSaveChecks]::Run($run.FullName)
        [TrainingSaveChecks]::RunCustomers($run.FullName)
    }else{
        [TrainingSaveChecks]::RunCampaigns($run.FullName,$Long.IsPresent)
    }
} | Tee-Object -FilePath "$run/summary.txt"

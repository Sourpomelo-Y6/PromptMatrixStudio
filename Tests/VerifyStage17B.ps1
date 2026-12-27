#requires -Version 7.0
param([int]$Days=1000,[switch]$Extended)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage="17B"
$run=New-Item -ItemType Directory "$repo/TestResults/$stage-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
$floor="$runtime/AutomaticFloor.cs"
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/CustomerAffinity.cs","$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs",$floor,"$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/CampaignTrials.cs"
[CampaignTrials]::Run($run.FullName,$Days,$Extended.IsPresent)

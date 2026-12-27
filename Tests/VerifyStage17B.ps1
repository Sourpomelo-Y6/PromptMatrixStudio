#requires -Version 7.0
param([int]$Days=1000,[switch]$Extended,[switch]$Design,[switch]$Overlap)
if($Overlap){$Design=$true; $Days=30}
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage=if($Design){"17C"}else{"17B"}
$run=New-Item -ItemType Directory "$repo/TestResults/$stage-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
$floor="$runtime/AutomaticFloor.cs"
$growth="$runtime/StaffGrowth.cs"
if($Design){
    $source=Get-Content $growth -Raw
    $key='var initial = new StaffAbility();'
    if($source.Split([string]$key).Length -ne 2){throw 'Review StaffGrowth initialization'}
    $growth="$run/StaffGrowth.cs"
    Set-Content $growth $source.Replace($key,'var initial = new StaffAbility(CampaignTrials.InitialLevel);')
}
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs","$runtime/WorkSchedule.cs",$growth,"$runtime/ManualFloor.cs",$floor,"$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/CampaignTrials.cs"
if($Design){[CampaignTrials]::Design($run.FullName,$Days,$Overlap.IsPresent)}else{[CampaignTrials]::Run($run.FullName,$Days,$Extended.IsPresent)}

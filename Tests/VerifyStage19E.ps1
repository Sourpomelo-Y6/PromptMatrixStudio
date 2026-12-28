#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Service')]
param(
    [Parameter(ParameterSetName='Replay',Mandatory)][switch]$Persistence,
    [Parameter(ParameterSetName='Replay')][ValidateRange(0,1000)][int]$Days=0,
    [Parameter(ParameterSetName='Damage',Mandatory)][switch]$Damage,
    [Parameter(ParameterSetName='Prior',Mandatory)][ValidatePattern('^19E-[a-f0-9]{32}$')][string]$Prior
)

$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage=if($PSCmdlet.ParameterSetName -eq 'Service'){'19E'}else{'19F'}
$run=New-Item -ItemType Directory "$repo/TestResults/$stage-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG','/langversion:9.0' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessGoals.cs","$runtime/GoalSession.cs","$runtime/GoalSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs",
    "$PSScriptRoot/PersonalitySaveChecks.cs","$PSScriptRoot/PersonalityChecks.cs","$PSScriptRoot/GoalSaveChecks.cs","$PSScriptRoot/TrainingSaveChecks.cs","$PSScriptRoot/CustomerSaveChecks.cs",
    "$runtime/BusinessLongRun.cs","$PSScriptRoot/CampaignSaveChecks.cs","$PSScriptRoot/ArrivalSaveChecks.cs"
& {
    if ($Prior) { [TrainingSaveChecks]::VerifyPrior($run.FullName,"$repo/TestResults/$Prior") }
    elseif ($Damage) { [TrainingSaveChecks]::VerifyDamage($run.FullName) }
    elseif ($Persistence) { [TrainingSaveChecks]::VerifyPersistence($run.FullName,$Days) }
    else { [TrainingSaveChecks]::RunPersonality($run.FullName) }
} | Tee-Object -FilePath "$run/summary.txt"

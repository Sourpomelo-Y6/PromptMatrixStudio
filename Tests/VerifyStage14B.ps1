#requires -Version 7.0

$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/14B-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
# Instrument only the temporary Debug copy. Keep the production fallback list.
$auto=Get-Content "$runtime/AutomaticFloor.cs" -Raw
$auto=$auto.Replace('if (adapt && !state.RecoveryOnly)', 'if (PolicyTrials.Current=="Standard" && adapt && !state.RecoveryOnly)')
$auto=$auto.Replace('string preferred = adapt', 'string preferred = PolicyTrials.Current=="Fast" && !state.RecoveryOnly ? NormalPlayRulesV2.Intense : PolicyTrials.Current=="Price" || adapt')
if(([regex]::Matches($auto,'PolicyTrials.Current')).Count -ne 3){throw 'Review automatic rules'}
Set-Content "$run/AutomaticFloor.cs" $auto
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$run/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/PolicyTrials.cs"
[PolicyTrials]::Run($run.FullName)

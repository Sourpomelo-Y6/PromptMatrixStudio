#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/13B-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
# Instrument only a temporary copy. The shipping four-seat limit stays in place.
$floor=Get-Content "$runtime/ManualFloor.cs" -Raw -Encoding utf8
$floor=$floor.Replace('seats > 4','seats > 5').Replace('public WaitReason WaitReasons','public string Trace = ""; public WaitReason WaitReasons').Replace('WaitReasons = next.WaitReasons;', 'Trace = next.Trace; WaitReasons = next.WaitReasons;').Replace('if (reason != WaitReason.None) visit.WaitReasons', 'visit.Trace += reason == WaitReason.NoSeat ? "S" : reason == WaitReason.NoStaff ? "E" : Recommend(visit.Id) == null ? "I" : "-"; if (reason != WaitReason.None) visit.WaitReasons')
# Switch one decision at a time in the isolated comparison process.
$auto=Get-Content "$runtime/AutomaticFloor.cs" -Raw -Encoding utf8
$auto=$auto.Replace('if (adapt && !state.RecoveryOnly)', 'if (!InvestmentAnalysis.NoSwitch && adapt && !state.RecoveryOnly)')
$auto=$auto.Replace('string preferred = adapt', 'string preferred = InvestmentAnalysis.PreferMatch || adapt')
if (!$auto.Contains('InvestmentAnalysis.NoSwitch') -or !$auto.Contains('InvestmentAnalysis.PreferMatch')) { throw 'Automatic rules changed' }
Set-Content "$run/AutomaticFloor.cs" $auto -Encoding utf8
Set-Content "$run/ManualFloor.cs" $floor -Encoding utf8
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$run/ManualFloor.cs","$run/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/InvestmentAnalysis.cs"
[InvestmentAnalysis]::Run($run.FullName) | Tee-Object -FilePath "$run/summary.txt"

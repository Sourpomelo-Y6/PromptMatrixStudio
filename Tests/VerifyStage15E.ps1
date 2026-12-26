#requires -Version 7.0
param([switch]$Year,[string]$Reference)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/15E-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$PSScriptRoot/GrowthTrials.cs","$PSScriptRoot/TrainingFloorChecks.cs"
[TrainingFloorChecks]::Run() | Tee-Object -FilePath "$run/summary.txt"
if ($Year) {
    [GrowthTrials]::Run($run.FullName,$true,$true)
    if ($Reference) {
        if ($Reference -notmatch '^15C-[0-9a-f]{32}$') { throw "Invalid reference" }
        foreach ($file in "days.csv","staff.csv") {
            if ((Get-FileHash "$run/$file").Hash -ne (Get-FileHash "$repo/TestResults/$Reference/$file").Hash) { throw "Mismatch $file" }
            Write-Host "Matched $file"
        }
    }
}

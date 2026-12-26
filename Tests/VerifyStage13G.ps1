#requires -Version 7.0
param([switch]$CompareStudies)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/13G-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/InvestmentReviewChecks.cs"
[InvestmentReviewChecks]::Run($run.FullName) | Tee-Object -FilePath "$run/summary.txt"
if ($CompareStudies) {
    $studies=@{ Base='13C-9dd5e42dc0a04b15bda809c9cefc3846'; Busy='13C-9530337aaec148e4aabc9899f290d171'; Combined='13C-2d908e98489c459fa9cdd31db89c5264' }
    foreach ($key in @($studies.Keys)) {
        $studies[$key]=Import-Csv "$repo/TestResults/$($studies[$key])/comfort20/summary.csv" |
            Where-Object { $_.match -eq 'False' -and $_.assets -eq 'All' }
    }
    $refs=Import-Csv "$run/references.csv"
    if ($refs.Count -ne 16) { throw 'Reference count' }
    foreach ($r in $refs) {
        $key=if ($r.order -in 'HWCS','HWSC') { 'Combined' } elseif ($r.order -in 'HS','HWS') { 'Busy' } else { 'Base' }
        $row=@($studies[$key] | Where-Object { $_.size -eq $r.size -and $_.order -eq $r.order })
        if ($row.Count -ne 1 -or $row[0].positive -ne $r.positive -or $row[0].paid -ne $r.paid -or
            [double]$row[0].median -ne [double]$r.median -or
            [Math]::Round([double]$row[0].net365) -ne [int]$r.net365) { throw "Study mismatch: $($r.size) $($r.order)" }
    }
    'PASS 16 Stage 13-C references' | Tee-Object -FilePath "$run/summary.txt" -Append
}

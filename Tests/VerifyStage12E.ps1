#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/12E-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/CampaignPlan.cs","$runtime/StaffingAdvice.cs","$runtime/BusinessAnalysis.cs","$PSScriptRoot/PayrollChecks.cs"
[PayrollChecks]::Run($run.FullName) | Tee-Object -FilePath "$run/summary.txt"
$rows=Import-Csv "$run/prices.csv"
if ($rows.Count -ne 220) {throw 'Missing comparison rows'}
$summary=foreach ($group in ($rows | Group-Object Policy,Price,Days)) {
    $g=$group.Group
    if (($g.Seed | Sort-Object -Unique).Count -ne 10) {throw 'Missing seeds'}
    $a=$g[0]
    $baseline=$rows | Where-Object { $_.Policy -eq 'None' -and $_.Days -eq $a.Days }
    $delta=foreach ($r in $g) {
        $base=$baseline | Where-Object Seed -eq $r.Seed
        [long]$r.Net-[long]$base.Net
    }
    [pscustomobject]@{
        Policy=$a.Policy; Price=$a.Price; Days=$a.Days
        HireDay=($g|Measure-Object HireDay -Average).Average
        WaitDay=($g|Measure-Object WaitDay -Average).Average
        Net=($g|Measure-Object Net -Average).Average
        VsNone=($delta|Measure-Object -Average).Average
        Wins=@($delta | Where-Object { $_ -gt 0 }).Count
        Completed=($g|Measure-Object Completed -Average).Average
    }
}
$summary | Export-Csv "$run/summary.csv"

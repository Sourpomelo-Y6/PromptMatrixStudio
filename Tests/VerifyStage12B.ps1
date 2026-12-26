#requires -Version 7
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/12B-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
function New-TestSource($file,$needle,$replacement) {
    $source=Get-Content "$runtime/$file.cs" -Raw
    if ($source.Split([string[]]@($needle),[StringSplitOptions]::None).Length -ne 2) { throw $needle }
    Set-Content "$run/$file.cs" $source.Replace($needle,$replacement)
}
New-TestSource AutomaticFloor 'if (Occupied.Any(v => v.Employee == employee))' 'if (!ShiftStudy.Active(employee,Time) || Occupied.Any(v => v.Employee == employee))'
New-TestSource DailyFinance 'RawSatisfaction = visit.Score.Total;' 'RawSatisfaction = ShiftStudy.Adjust(Employee,visit.Score.Total);'
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$run/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$run/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$PSScriptRoot/ShiftStudy.cs"
[ShiftStudy]::Run($run.FullName)
$rows=Import-Csv "$run/study.csv"
if ($rows.Count -ne 266 -or ($rows | Where-Object Shortage -ne 0)) { throw 'Coverage or funding' }
$summary=foreach ($group in ($rows | Group-Object Live,Policy,N,Recovery,Days)) {
    $g=$group.Group
    function Get-StudySum($field) { ($g | Measure-Object $field -Sum).Sum }
    $a=$g[0]
    $count=if ($a.Days -eq 30) {10} else {3}
    if ($g.Count -ne $count -or ($g.Seed | Sort-Object -Unique).Count -ne $count) { throw 'Seeds' }
    $net=Get-StudySum Net
    $pay=(Get-StudySum Cost)
    if ($a.Policy -ne 'Base') { $pay-=30*$a.N*$a.Days*$count }
    if ($a.Policy -eq 'Hire') { $pay-=1000*$count }
    [pscustomobject]@{
        Series=$group.Name; Seeds=$count; Net=$net/$count
        LowerPay=($net+$pay/5)/$count; HigherPay=($net-$pay/5)/$count
        Done=(Get-StudySum Done); Visits=(Get-StudySum Visits); Timeout=(Get-StudySum Timeout)
        Satisfaction=(Get-StudySum Score)/(Get-StudySum Done)
        Match=(Get-StudySum Met)/(Get-StudySum Requests)
        Regular=(Get-StudySum Regular); Caps=(Get-StudySum Caps); Closed=(Get-StudySum Closed)
        Gap=(Get-StudySum Gap)/$count
    }
}
$summary | Export-Csv "$run/summary.csv"
Write-Host "PASS $($rows.Count) checkpoints"

#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/10H-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$PSScriptRoot/ExpansionChecks.cs"
[ExpansionChecks]::Run($run.FullName) | Tee-Object -FilePath "$run/summary.txt"
Import-Csv "$run/days.csv" | Group-Object Scenario,Seats,Staff,Waiting | ForEach-Object {
    $rows=$_.Group
    $totals=[ordered]@{Scenario=$rows[0].Scenario;Seats=$rows[0].Seats;Staff=$rows[0].Staff;Waiting=$rows[0].Waiting}
    foreach($key in 'Completed','Full','Timeout','Closing','Sales','Expenses','Net','Fifth'){
        $totals[$key]=($rows | Measure-Object $key -Sum).Sum
    }
    $totals.Balance=$rows[-1].Balance
    [pscustomobject]$totals
} | Export-Csv "$run/totals.csv"
$days=Import-Csv "$run/days.csv"
$comparison=foreach($group in $days | Group-Object Scenario,Staff,Waiting){
    $four=@($group.Group | Where-Object Seats -eq 4 | Sort-Object Day)
    $five=@($group.Group | Where-Object Seats -eq 5 | Sort-Object Day)
    if($four.Count -ne 5 -or $five.Count -ne 5){throw "Incomplete comparison $($group.Name)"}
    $gain=$improved=$delta=0
    for($i=0;$i -lt 5;$i++){
        $diff=[int]$five[$i].Completed-[int]$four[$i].Completed
        if($diff -gt 0){$improved++}
        $gain+=$diff
        $delta+=[int]$five[$i].Sales-[int]$four[$i].Sales
    }
    if($delta -ne ([int]$five[4].Balance-[int]$four[4].Balance)){throw 'Expenses changed'}
    [pscustomobject]@{Scenario=$four[0].Scenario;Staff=$four[0].Staff;Waiting=$four[0].Waiting
        ImprovedDays=$improved;ExtraCompleted=$gain;ExtraSales=$delta
        DemandMet=($improved -ge 2 -and $gain -gt 0)
        MaxCostForProfit=if($delta -gt 0){$delta-1}else{$null}}
}
$comparison | Export-Csv "$run/comparison.csv"
$comparison | Format-Table

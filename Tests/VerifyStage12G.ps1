#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/12G-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/CampaignPlan.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/StaffingAdviceChecks.cs"
[StaffingAdviceChecks]::Run($run.FullName) | Tee-Object -FilePath "$run/summary.txt"
$rows=Import-Csv "$run/policies.csv"
$summary=foreach ($group in ($rows|Group-Object Staff,Policy)) {
    $g=$group.Group
    if ($g.Count -ne 10) {throw "Missing results"}
    function Get-PolicySum($field) { ($g|Measure-Object $field -Sum).Sum }
    [pscustomobject]@{
        Staff=$g[0].Staff; Policy=$g[0].Policy
        Net=(Get-PolicySum Net)/10; Personnel=(Get-PolicySum Personnel)/10
        Completed=(Get-PolicySum Completed)/10
        MatchPercent=[math]::Round(100*(Get-PolicySum Met)/(Get-PolicySum Requests),1)
        OffShift=(Get-PolicySum OffShift)/10; WaitStaff=(Get-PolicySum WaitStaff)/10
        WaitSeat=(Get-PolicySum WaitSeat)/10; Recovery=(Get-PolicySum Recovery)/10
    }
}
$summary | Export-Csv "$run/summary.csv"
$summary | Format-Table

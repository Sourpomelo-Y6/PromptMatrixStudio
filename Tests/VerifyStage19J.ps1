#requires -Version 7.0
param([switch]$Stage19K)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage=if($Stage19K){'19K'}else{'19J'}
$run=New-Item -ItemType Directory "$repo/TestResults/$stage-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
function New-TrialSource($name,$changes) {
    $s=Get-Content "$runtime/$name.cs" -Raw
    foreach($key in $changes.Keys){
        if ([regex]::Matches($s,[regex]::Escape($key)).Count -ne 1){throw "Anchor mismatch: $key"}
        $s=$s.Replace($key,$changes[$key])
    }
    Set-Content "$run/$name.cs" $s
}
New-TrialSource NormalPlaySessionV3 @{
    'actions.Count - 1 => 8'='actions.Count - 1 => Stage19J.Comfort'
}
New-TrialSource CustomerAffinity @{
    'next.Record(guest, current).Score < 4'='next.Record(guest, current).Score < Stage19J.Required(picks.Values,current,best.Key.Employee)'
}
$files=@("$repo/PromptMatrixStudio/Common/StudioStorage.cs","$runtime/NormalPlaySessionV2.cs","$run/NormalPlaySessionV3.cs","$runtime/ManualFloor.cs","$runtime/StaffGrowth.cs","$run/CustomerAffinity.cs")
foreach($name in 'NormalPlaySession AutomaticFloor FloorStorage DailyFinance ServiceRecords OpeningConditions ArrivalPlan BusinessSave BusinessAnalysis StaffingAdvice WorkSchedule CampaignPlan CampaignDay BusinessGoals GoalSession GoalSave'.Split(' ')){
    $files+="$runtime/$name.cs"
}
foreach($name in 'CampaignChecks GoalTrials BusinessGoalChecks EquipmentLedgerChecks ArrivalChecks DailyFinanceChecks StaffingAdviceChecks Stage19J'.Split(' ')){
    $files+="$PSScriptRoot/$name.cs"
}
$define=if($Stage19K){'/define:DEBUG,STAGE19K'}else{'/define:DEBUG'}
Add-Type -CompilerOptions $define,'/optimize-','/langversion:9.0' -Path $files
[Stage19J]::Run($run.FullName)

#requires -Version 7.0
param([ValidateSet('smoke','wide','long','review')][string]$Scope='wide',
    [ValidatePattern('^19I-wide-[0-9a-f]{32}$')][string]$Baseline)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/19I-$Scope-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
if($Scope -eq 'review'){
    if(!$Baseline){throw 'Specify the wide analysis directory'}
    $cases=Get-Content "$repo/TestResults/$Baseline/cases.csv"
    if(!$cases -or ($cases | Where-Object {$_ -notmatch '^(early|late|new|regular|proxy|mix|rotate),(4|32),[2-5],(base|price|quality|fast|regular|train|ads|spread|quiet)$'})){
        throw 'Invalid or empty case list'
    }
    $cases | Set-Content "$run/cases.csv" -Encoding utf8NoBOM
}
function New-TrialSource($name,$changes) {
    $s=Get-Content "$runtime/$name.cs" -Raw
    foreach($key in $changes.Keys){
        if ([regex]::Matches($s,[regex]::Escape($key)).Count -ne 1){throw "Anchor mismatch: $key"}
        $s=$s.Replace($key,$changes[$key])
    }
    Set-Content "$run/$name.cs" $s
}
New-TrialSource StaffGrowth @{
    'var initial = new StaffAbility();'='var initial = new StaffAbility(BusinessPersonality.Level);'
}
$files=@("$repo/PromptMatrixStudio/Common/StudioStorage.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs","$runtime/ManualFloor.cs","$run/StaffGrowth.cs")
foreach($name in 'NormalPlaySession AutomaticFloor FloorStorage DailyFinance ServiceRecords OpeningConditions ArrivalPlan BusinessSave BusinessAnalysis StaffingAdvice WorkSchedule CustomerAffinity CampaignPlan CampaignDay BusinessGoals GoalSession GoalSave'.Split(' ')){
    $files+="$runtime/$name.cs"
}
foreach($name in 'CampaignChecks GoalTrials BusinessGoalChecks EquipmentLedgerChecks ArrivalChecks DailyFinanceChecks StaffingAdviceChecks BusinessPersonality'.Split(' ')){
    $files+="$PSScriptRoot/$name.cs"
}
$define='/define:DEBUG,STAGE19I'
Add-Type -CompilerOptions $define,'/optimize-','/langversion:9.0' -Path $files
[BusinessPersonality]::Run($run.FullName,$Scope)

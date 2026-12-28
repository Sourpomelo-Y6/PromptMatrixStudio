#requires -Version 7.0
param([ValidateSet('smoke','wide','long')][string]$Scope='wide',[switch]$Stage19C)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/$($Stage19C ? "19C" : "19B")-$Scope-$([guid]::NewGuid().ToString('N'))"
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
    'private int? affinityPoints;'='private int? affinityPoints; internal int Profile;'
    'affinityPoints = source.affinityPoints;'='affinityPoints = source.affinityPoints; Profile = source.Profile;'
    'PreviewWithLimit(State, action, true, TurnLimit)'='PreviewWithLimit(State, action, true, TurnLimit, BusinessPersonality.ForAction(Profile,actions))'
}
New-TrialSource NormalPlaySessionV2 @{
    'bool enableSpecials, int limit)'='bool enableSpecials, int limit, int profile = 0)'
    'var weights = Weights(s, action);'='var weights = BusinessPersonality.Adjust(Weights(s, action), s, action, profile);'
}
New-TrialSource ManualFloor @{
    'play.SetAffinity(affinity.Stars, affinity.Points);'='play.SetAffinity(affinity.Stars, affinity.Points); play.Profile = BusinessPersonality.Assign(employee,v.Guest,affinity.Stars,visits.Count(x=>x.Number<v.Number && x.Guest==v.Guest));'
}
New-TrialSource StaffGrowth @{
    'var initial = new StaffAbility();'='var initial = new StaffAbility(BusinessPersonality.Level);'
}
$files=@("$repo/PromptMatrixStudio/Common/StudioStorage.cs","$run/NormalPlaySessionV2.cs","$run/NormalPlaySessionV3.cs","$run/ManualFloor.cs","$run/StaffGrowth.cs")
foreach($name in 'NormalPlaySession AutomaticFloor FloorStorage DailyFinance ServiceRecords OpeningConditions ArrivalPlan BusinessSave BusinessAnalysis StaffingAdvice WorkSchedule CustomerAffinity CampaignPlan CampaignDay BusinessGoals GoalSession'.Split(' ')){
    $files+="$runtime/$name.cs"
}
foreach($name in 'CampaignChecks GoalTrials BusinessGoalChecks EquipmentLedgerChecks ArrivalChecks DailyFinanceChecks StaffingAdviceChecks BusinessPersonality'.Split(' ')){
    $files+="$PSScriptRoot/$name.cs"
}
$define = $Stage19C ? '/define:DEBUG,STAGE19C' : '/define:DEBUG'
Add-Type -CompilerOptions $define,'/optimize-','/langversion:9.0' -Path $files
[BusinessPersonality]::Run($run.FullName,$Scope)

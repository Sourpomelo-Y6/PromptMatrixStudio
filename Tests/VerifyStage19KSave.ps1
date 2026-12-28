#requires -Version 7.0
param([switch]$Legacy,[switch]$Daily)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/19K-save-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
function New-CheckSource($name,$pairs){
    $s=Get-Content "$runtime/$name.cs" -Raw
    foreach($key in $pairs.Keys){
        if(!$s.Contains($key)){throw $key}
        $s=$s.Replace($key,$pairs[$key])
    }
    Set-Content "$run/$name.cs" $s
}
$version=if($Legacy){12}else{13}
New-CheckSource BusinessSave @{
    'RuleVersion == PersonalityRule;'='RuleVersion == PersonalityRule || RuleVersion == 13;'
    'version <= PersonalityRule'='version <= 13'
    'newPersonality ? PersonalityRule :'="newPersonality ? $version :"
    'var customers = customerFactory?.Invoke();'='var customers = customerFactory?.Invoke(); if(customers is CustomerDay day) day.Morning.Relax=RuleVersion==13;'
}
New-CheckSource CustomerAffinity @{
    'private readonly Dictionary<string, string> picks'='internal bool Relax; private readonly Dictionary<string, string> picks'
    'new CustomerMorning { Day'='new CustomerMorning { Relax=Relax, Day'
    'next.Record(guest, current).Score < 4'='next.Record(guest, current).Score < (Relax && Stage19J.Required(picks.Values,current,best.Key.Employee)==2 ? 2 : 4)'
}
if($Daily){Copy-Item "$runtime/GoalYear.cs" "$run/GoalYear.cs"}else{
New-CheckSource GoalYear @{
    'ResolveDataFile,!neutral,neutral'='ResolveDataFile,false,neutral'
}
}
New-CheckSource StaffingYear @{
    'roster!=null?12:'="roster!=null?${version}:"
    'bool disk=restart || benchmark || (policies && (!training || endurance) && day<=365);'='bool disk=benchmark || day==1;'
    '|| day>365 ||'='|| day>1 ||'
    'if(restart) b=copy;'='b=copy;'
}
$helper=Get-Content "$PSScriptRoot/Stage19J.cs" -Raw
$helper.Substring(0,$helper.IndexOf('    public static void Run'))+'}' | Set-Content "$run/Stage19J.cs"
Add-Type -CompilerOptions '/define:DEBUG,STAGE18I' -Path "$run/Stage19J.cs","$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$run/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$run/CustomerAffinity.cs","$runtime/CampaignPlan.cs","$runtime/BusinessLongRun.cs","$runtime/StaffingAdvice.cs","$run/StaffingYear.cs","$runtime/BusinessGoals.cs","$runtime/GoalSession.cs","$runtime/GoalSave.cs","$runtime/GoalAnalysis.cs","$run/GoalYear.cs"
[PromptMatrixGame.Rules.GoalYearChecks]::Check19($run.FullName, $false)
Get-Content "$run/result.txt"

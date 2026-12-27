#requires -Version 7.0
param([switch]$Stage16C,[switch]$Stage16E)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage=if($Stage16E){'16E'}elseif($Stage16C){'16C'}else{'16B'}
$run=New-Item -ItemType Directory "$repo/TestResults/$stage-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
function Edit-TrialSource($name,$changes) {
    $source=Get-Content "$runtime/$name.cs" -Raw
    foreach($key in $changes.Keys){
        if($source.Split([string]$key).Length -ne 2){throw "Review $name $key"}
        $source=$source.Replace($key,$changes[$key])
    }
    Set-Content "$run/$name.cs" $source
}
$floor="$runtime/AutomaticFloor.cs"
if(!$Stage16E){
    Edit-TrialSource AutomaticFloor @{
        '(matches(employee, visit.Guest) ? 1 : 0)'='AffinityTrials.Rank(employee,visit.Guest)'
        'customers?.Completed(employee) ?? 0'='AffinityTrials.Load(employee)'
    }
    $floor="$run/AutomaticFloor.cs"
}
Edit-TrialSource OpeningConditions @{
    'private OpeningConditions(int day)'='internal void Pick(string g,string s) => regulars[g]=(RegularSince(g).Value,s); private OpeningConditions(int day)'
}
Edit-TrialSource StaffingAdvice @{
    'ids.Where(id => Fatigue(id) < EmployeeShift.Limit)'='ids.Where(id => Fatigue(id) < EmployeeShift.Limit && AffinityTrials.Available(id))'
}
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/CustomerAffinity.cs","$runtime/CampaignPlan.cs","$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs",$floor,"$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$run/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$run/StaffingAdvice.cs","$PSScriptRoot/AffinityTrials.cs"
[AffinityTrials]::Run($run.FullName,($Stage16C -or $Stage16E),$Stage16E.IsPresent)

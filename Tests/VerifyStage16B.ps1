#requires -Version 7.0
param([switch]$Stage16C)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage=if($Stage16C){'16C'}else{'16B'}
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
Edit-TrialSource NormalPlaySessionV2 @{
    'int turnLimit, int billedActions)'='int turnLimit, int billedActions, int? trialPoints=null)'
    'Affinity = state.Matches ? 5 : 0;'='Affinity = trialPoints ?? (state.Matches ? 5 : 0);'
}
Edit-TrialSource NormalPlaySessionV3 @{
    'public NormalPlayScoreV2 Score {'='internal int? TrialPoints; public NormalPlayScoreV2 Score {'
    'Score = source.Score;'='Score = source.Score; TrialPoints=source.TrialPoints;'
    'new NormalPlayScoreV2(final, actions, TurnLimit, ActionCount)'='new NormalPlayScoreV2(final, actions, TurnLimit, ActionCount, TrialPoints)'
}
Edit-TrialSource AutomaticFloor @{
    '.ThenByDescending(c => c.Match)'='.ThenByDescending(c => AffinityTrials.Rank(c.Employee,visit.Guest))'
    '.ThenBy(c => c.Employee, StringComparer.Ordinal)'='.ThenBy(c => AffinityTrials.Load(c.Employee)).ThenBy(c => c.Employee, StringComparer.Ordinal)'
}
Edit-TrialSource OpeningConditions @{
    'private OpeningConditions(int day)'='internal void Pick(string g,string s) => regulars[g]=(RegularSince(g).Value,s); private OpeningConditions(int day)'
}
Edit-TrialSource StaffingAdvice @{
    'ids.Where(id => Fatigue(id) < EmployeeShift.Limit)'='ids.Where(id => Fatigue(id) < EmployeeShift.Limit && AffinityTrials.Available(id))'
}
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$run/NormalPlaySessionV2.cs","$run/NormalPlaySessionV3.cs",
    "$runtime/CustomerAffinity.cs","$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$run/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$run/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$run/StaffingAdvice.cs","$PSScriptRoot/AffinityTrials.cs"
[AffinityTrials]::Run($run.FullName,$Stage16C.IsPresent)

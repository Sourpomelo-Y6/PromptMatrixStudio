#requires -Version 7.0
param([switch]$BusyOnly,[switch]$Combined)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/13C-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
# Only the disposable Debug copies permit experimental equipment.
$files=@("$repo/PromptMatrixStudio/Common/StudioStorage.cs","$PSScriptRoot/EquipmentTrials.cs")
foreach ($name in 'NormalPlaySession','NormalPlaySessionV2','NormalPlaySessionV3','WorkSchedule','StaffGrowth','ManualFloor','AutomaticFloor','FloorStorage','DailyFinance','ServiceRecords','OpeningConditions','ArrivalPlan','BusinessSave','BusinessAnalysis','StaffingAdvice') {
    $source=Get-Content "$runtime/$name.cs" -Raw -Encoding utf8
    $copy=switch ($name) {
        'WorkSchedule' { $source.Replace('Fatigue - RecoveryAmount(restRoom))', 'Fatigue - RecoveryAmount(restRoom) - EquipmentTrials.OffBonus)') }
        'AutomaticFloor' { $source.Replace('string preferred = adapt','string preferred = EquipmentTrials.PreferMatch || adapt') }
        'ManualFloor' { $source.Replace('seats > 4','seats > 5') }
        'DailyFinance' { $source.Replace('expected -= MorningRecovery;', 'expected -= EmployeeShift.Recovery + EquipmentTrials.RestBonus;').Replace('floor.WaitingCapacity != next.Capacity || floor.WaitingPatience != 4','floor.WaitingCapacity < next.Capacity || floor.WaitingCapacity > next.Capacity+1 || floor.WaitingPatience < 4 || floor.WaitingPatience > 5') }
        'StaffingAdvice' { $source.Replace('seats > 4','seats > 5').Replace('EmployeeShift.Limit - book.MorningRecovery :','EmployeeShift.Limit - EmployeeShift.Recovery - EquipmentTrials.RestBonus :') }
        default { $files+="$runtime/$name.cs" }
    }
    if ($null -ne $copy) {
        if ($copy -ceq $source) { throw "Rules changed: $name" }
        Set-Content "$run/$name.cs" $copy -Encoding utf8
        $files+="$run/$name.cs"
    }
}
Add-Type -CompilerOptions '/define:DEBUG' -Path $files
[EquipmentTrials]::Run($run.FullName,($BusyOnly -or $Combined),$Combined.IsPresent)

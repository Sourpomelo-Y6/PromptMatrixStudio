#requires -Version 7.0
param([switch]$Stage15C)

$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$stage=if($Stage15C){"15C"}else{"15B"}
$run=New-Item -ItemType Directory "$repo/TestResults/$stage-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
# Only instrument the temporary Debug sources.
$finance=Get-Content "$runtime/DailyFinance.cs" -Raw
$finance=$finance.Replace('schedule.Shifts[Employee].AdjustSatisfaction(RawSatisfaction.Value);','GrowthTrials.Quality(Employee,schedule.Shifts[Employee].AdjustSatisfaction(RawSatisfaction.Value));')
$finance=$finance.Replace('p => p.Value.NextFatigue(', 'p => GrowthTrials.Fatigue(p.Key,p.Value,p.Value.NextFatigue(').Replace('costs.Has(Equipment.RestRoom)), StringComparer.Ordinal','costs.Has(Equipment.RestRoom))), StringComparer.Ordinal')
if(([regex]::Matches($finance,'GrowthTrials')).Count -ne 2){throw 'Review finance hooks'}
Set-Content "$run/DailyFinance.cs" $finance
$floor=Get-Content "$runtime/ManualFloor.cs" -Raw
$marker='if (play.Phase == PlayPhaseV3.Finished) MarkPaid(v);'
if($floor.Split($marker).Length -ne 2){throw 'Review automatic step'}
$extra=@"
if (play.Phase == PlayPhaseV3.Ready && GrowthTrials.Fast(v.Employee))
                    {
                        if (!ChooseAutomatic(v)) return false;
                        bool extra = v.Switching
                            ? play.TryChoose(play.Cursor) && play.TrySwitch(play.Cursor, v.Reservation)
                            : play.TryPlay(play.Cursor, v.Reservation) == ActionBlockV2.None;
                        v.Reservation = null;
                        v.Switching = false;
                        if (!extra || !play.TryRead(play.Cursor)) throw new InvalidOperationException();
                    }
                    $marker
"@
Set-Content "$run/ManualFloor.cs" $floor.Replace($marker,$extra)
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$run/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$run/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/GrowthTrials.cs"
[GrowthTrials]::Run($run.FullName,$Stage15C.IsPresent)

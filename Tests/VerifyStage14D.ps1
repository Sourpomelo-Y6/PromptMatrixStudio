#requires -Version 7.0
param([switch]$Baseline, [ValidatePattern('^(18IP-[a-f0-9]{12}|17IP-[a-f0-9]{12}|15IP-[a-f0-9]{12}|14I-year-[a-f0-9]{32}|15F-year-[a-f0-9]{32}|16F-year-[a-f0-9]{32}|14D-[a-f0-9]{32}|13IP-[a-f0-9]{12})$')][string]$ReadRun)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime='UnityGame/Assets/PromptMatrixGame/Runtime'
$run=New-Item -ItemType Directory "$repo/TestResults/14D-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
$files=@("$repo/PromptMatrixStudio/Common/StudioStorage.cs","$PSScriptRoot/SaveProbe.cs")
if(!$Baseline){ $files+="$repo/$runtime/StaffGrowth.cs","$repo/$runtime/CustomerAffinity.cs","$repo/$runtime/CampaignPlan.cs","$repo/$runtime/BusinessGoals.cs","$repo/$runtime/GoalSession.cs","$repo/$runtime/GoalSave.cs","$repo/$runtime/GoalAnalysis.cs" }
foreach($name in 'NormalPlaySession','NormalPlaySessionV2','NormalPlaySessionV3','WorkSchedule','ManualFloor','AutomaticFloor','FloorStorage','DailyFinance','ServiceRecords','OpeningConditions','ArrivalPlan','BusinessSave','BusinessAnalysis','BusinessLongRun','StaffingAdvice','StaffingYear'){
    $path="$runtime/$name.cs"
    $s=if($Baseline){(git -C $repo show "8e8b4da:$path") -join "`n"}else{Get-Content "$repo/$path" -Raw}
    if(!$s){throw $path}
    if($name -eq 'StaffingYear'){
        if($ReadRun){
            if($ReadRun -like '16F-year-*' -or $ReadRun -like '17IP-*' -or $ReadRun -like '18IP-*'){
                $s=$s.Replace('customerFactory:customers ?', 'customerFactory:true ?')
            }
            $s=$s.Replace('var b=Load(true);','
                if(Probe.Id!=Guid.Empty) {
                id=Probe.Id;
                var prior=Load();
                Require(prior.Phase==BusinessPhase.Preparing && prior.Draft==null);
                prior.Generation--;
                prior.Save(BusinessPhase.Preparing);
                Require(Probe.Matched);
                return; }
                var b=Load(true);')
        }
        $s=$s.Replace('ResolveDataFile,true,null','ResolveDataFile,false,null').Replace('day<=365','day<=1000').Replace('day==365;','day==365 || day==1000;').Replace('b.History.Sum(d=>d.Visits.Count)==2737 && b.CurrentPlan.Day==366','b.History.Take(365).Sum(d=>d.Visits.Count)==2737 && b.CurrentPlan.Day==1001').Replace('days=365 visits=2737','days=1000 visits={b.History.Sum(d=>d.Visits.Count)}')
        $s=$s.Replace('Require(f.Advance(f.Revision));','Probe.Reset(); Require(f.Advance(f.Revision));').Replace('steps.Add(timer.Elapsed.TotalMilliseconds);','steps.Add(timer.Elapsed.TotalMilliseconds); if(benchmark) Probe.Record(day,"step");')
        $s=$s.Replace('var copy=Load();','Probe.Reset(); var copy=Load();').Replace('reload.Add(timer.Elapsed.TotalMilliseconds);','reload.Add(timer.Elapsed.TotalMilliseconds); Probe.Record(day,"reload");')
    }
    if($name -eq 'BusinessSave'){
        $s=$s.Replace('var bytes = file.Load();','var bytes = file.Load(); Probe.Mark(0);').Replace('file.Write(stream.ToArray());','var payload14 = stream.ToArray(); Probe.Mark(1); if(!Probe.Check(payload14)) file.Write(payload14); Probe.Mark(2);')
        $s=$s.Replace('if (UsesProgression) RestoreMorning(r);','Probe.Mark(5); if (UsesProgression) RestoreMorning(r); Probe.Mark(3);').Replace('floor.Attach(new Journal(this, floor, payload));','Probe.Mark(5); floor.Attach(new Journal(this, floor, payload)); Probe.Mark(4);').Replace('Require(expected == Generation','Probe.Mark(5); Require(expected == Generation')
        $s=$s.Replace('int? purchased = (buy','Probe.Mark(5); int? purchased = (buy')
    }
    if($name -eq 'StaffingYear' -and (!$s.Contains('day<=1000') -or !$s.Contains('ResolveDataFile,false,null') -or
        !$s.Contains('Probe.Record(day,"reload")') -or !$s.Contains('Probe.Record(day,"step")') -or
        ($ReadRun -and !$s.Contains('prior.Generation--')))){ throw "Review $name instrumentation" }
    if($name -eq 'BusinessSave' -and (!$s.Contains('Probe.Check(payload14)') -or
        ([regex]::Matches($s,'Probe\.Mark\(')).Count -ne 9)){throw "Review $name instrumentation"}
    Set-Content "$run/$name.cs" $s
    $files+="$run/$name.cs"
}
Add-Type -CompilerOptions '/define:DEBUG,STAGE12I_DAILY' -Path $files
if($ReadRun){
    # Load only copies of mock year fixtures. The source slot is never opened by the game.
    $rel="Businesses/$('a'*64)"
    $src="$repo/TestResults/$ReadRun/$rel"
    $slot=@(Get-ChildItem -LiteralPath $src -Filter '*.business' -File)
    if($slot.Count -ne 1 -or $slot[0].Name -notmatch '^[0-9a-f]{32}\.business$'){throw 'Unexpected fixture'}
    $dest=New-Item -ItemType Directory "$run/$rel" -Force
    foreach($suffix in '','.bak','.lock'){
        Copy-Item -LiteralPath ($slot[0].FullName+$suffix) -Destination $dest.FullName
    }
    [PromptMatrixGame.Rules.Probe]::Prepare($slot[0].BaseName,(Join-Path $dest.FullName $slot[0].Name))
}
[PromptMatrixGame.Rules.Probe]::Run($run.FullName,$Baseline.IsPresent)
if($ReadRun){
    if(![PromptMatrixGame.Rules.Probe]::Matched){throw 'No match'}
    "PASS $ReadRun round trip" | Tee-Object -FilePath "$run/result.txt"
}

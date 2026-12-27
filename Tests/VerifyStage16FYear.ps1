#requires -Version 7.0
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/16F-year-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
# Adapt only the mock year fixture.
$fixture=(Get-Content "$runtime/BusinessLongRun.cs" -Raw).Replace(
    'class FixtureJournal : ITrainingJournal','class FixtureJournal : ICustomerJournal').Replace(
    'public bool UsesTraining { get; }','public bool UsesTraining { get; } public ICustomerSeating Seating { get; set; }')
Set-Content "$run/BusinessLongRun.cs" $fixture
$year=(Get-Content "$runtime/StaffingYear.cs" -Raw).Replace(
    'create && policies,create && training);','create && policies,create && training, customerFactory:Profiles);').Replace(
    'var b=Load(true);','ICustomerDay Profiles() => new CustomerDay(
                staff.ToDictionary(s=>s,s=>new[]{s,"kind"}),
                guests.ToDictionary(g=>g,g=>new[]{staff[Array.IndexOf(guests,g)],"kind"}));
            var b=Load(true);
            Require(b.RuleVersion==9);'
).Replace('f.Attach(capture);','capture.Seating=b.Customers; f.Attach(capture);').Replace(
    'reload.Add(timer.Elapsed.TotalMilliseconds);','reload.Add(timer.Elapsed.TotalMilliseconds);
                        var before=((CustomerDay)b.Customers).Morning;
                        var after=((CustomerDay)copy.Customers).Morning;
                        Require(before.Day==after.Day && after.Day==day+1);
                        foreach(var g in guests)
                        {
                            Require(before.Preferred(g)==after.Preferred(g));
                            foreach(var s in staff)
                                Require(before.Record(g,s).Equals(after.Record(g,s)) && before.Completed(s)==after.Completed(s));
                        }'
)
Set-Content "$run/StaffingYear.cs" $year
Add-Type -CompilerOptions '/define:DEBUG,STAGE12I_DAILY' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/BusinessAnalysis.cs","$runtime/CustomerAffinity.cs","$run/BusinessLongRun.cs","$runtime/StaffingAdvice.cs","$run/StaffingYear.cs"
[PromptMatrixGame.Rules.StaffingYearChecks]::Training($run.FullName)

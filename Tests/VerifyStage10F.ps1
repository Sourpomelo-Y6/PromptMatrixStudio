#requires -Version 7.0
param([ValidatePattern('^10E-[0-9a-f]{32}$')][string]$LegacyRun)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/10F-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/CampaignPlan.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/ProgressionSaveChecks.cs","$PSScriptRoot/ServiceRecordsChecks.cs","$PSScriptRoot/GrowthChecks.cs","$PSScriptRoot/RegularChecks.cs"
$legacy=$null
if($LegacyRun){
    $fp='b'*64
    $source="$repo/TestResults/$LegacyRun/Businesses/$fp"
    $target=New-Item -ItemType Directory "$run/Businesses/$fp"
    foreach($file in Get-ChildItem $source -File -Filter '*.business'){
        if([BitConverter]::ToInt32([IO.File]::ReadAllBytes($file.FullName),0) -ne 3){continue}
        if($legacy){throw 'Expected one format 3 fixture'}
        foreach($suffix in '','.bak','.lock'){
            Copy-Item -LiteralPath ($file.FullName+$suffix) -Destination $target.FullName
        }
        $legacy=$file.BaseName
    }
    if(!$legacy){throw 'Missing format 3 fixture'}
}
[RegularChecks]::Run($run.FullName,$legacy) | Tee-Object -FilePath "$run/summary.txt"

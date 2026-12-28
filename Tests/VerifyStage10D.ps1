#requires -Version 7.0
param([ValidatePattern('^9F-[0-9a-f]{12}$')][string]$LegacyRun)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$run=New-Item -ItemType Directory "$repo/TestResults/10D-$([guid]::NewGuid().ToString('N'))"
Write-Host $run.FullName
Add-Type -CompilerOptions '/define:DEBUG' -Path "$repo/PromptMatrixStudio/Common/StudioStorage.cs",
    "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs",
    "$runtime/WorkSchedule.cs","$runtime/StaffGrowth.cs","$runtime/ManualFloor.cs","$runtime/AutomaticFloor.cs","$runtime/FloorStorage.cs",
    "$runtime/DailyFinance.cs","$runtime/ServiceRecords.cs","$runtime/OpeningConditions.cs",
    "$runtime/ArrivalPlan.cs","$runtime/BusinessSave.cs","$runtime/CampaignPlan.cs","$runtime/StaffingAdvice.cs","$PSScriptRoot/ProgressionSaveChecks.cs","$PSScriptRoot/ServiceRecordsChecks.cs"
$legacy=$null
if($LegacyRun){
    $source="$repo/TestResults/$LegacyRun"
    $fp=(Get-FileHash "$source/package/manifest.json").Hash.ToLowerInvariant()
    $files=@(Get-ChildItem "$source/1024x768/Businesses/$fp" -File -Filter '*.business')
    if($files.Count -ne 1){throw 'Expected one 9-G business'}
    $target=New-Item -ItemType Directory "$run/Businesses/$fp"
    foreach($suffix in '','.bak','.lock'){
        Copy-Item -LiteralPath ($files[0].FullName+$suffix) -Destination $target.FullName
    }
    $legacy=Join-Path $target.FullName $files[0].Name
}
[ProgressionSaveChecks]::Run($run.FullName,$legacy) | Tee-Object -FilePath "$run/summary.txt"

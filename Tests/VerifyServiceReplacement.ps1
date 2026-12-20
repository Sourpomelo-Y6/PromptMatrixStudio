#requires -Version 7
param([ValidatePattern('^[a-f0-9]{12}$')][string]$PendingId='ba92126a1c4a',
      [ValidatePattern('^[a-f0-9]{12}$')][string]$FixtureId='1102e8875318')
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$root="$results/I6Replace-$([guid]::NewGuid().ToString('N').Substring(0,12))"
$exe="$results/UnityBuild/Latest/PromptMatrixGame.exe"
$fixture="$results/G6-$PendingId"
$wpf="$results/I44-$FixtureId"
$name=(Get-FileHash "$fixture/package/manifest.json").Hash.ToLowerInvariant()+'.json'
$inputHash=(Get-FileHash "$fixture/$name").Hash
$pending=Get-Content "$fixture/$name" -Raw|ConvertFrom-Json
if($pending.generation -ne 19 -or $pending.active[0].fee -ne 80){throw 'Expected G6 manual checkout'}
New-Item -ItemType Directory "$root/v2","$root/v3/package/images"|Out-Null
Write-Host $root
Copy-Item -LiteralPath "$fixture/package" -Destination "$root/v2/package" -Recurse
Copy-Item -LiteralPath "$fixture/$name" -Destination "$root/v2"
Copy-Item -LiteralPath "$wpf/manifest.json" -Destination "$root/v3/package"
foreach($pic in 'A','B','C','D','exit'){
    Copy-Item -LiteralPath "$wpf/images/$pic.png" -Destination "$root/v3/package/images"
}
function Invoke-Stage($folder,$stage){
    $run="$root/$folder"
    $log="$run/$stage.log"
    $report="$run/$stage.json"
    $p=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
        '-screen-fullscreen','0','-screen-width',1600,'-screen-height',900,
        '--service-save-stage',$stage,'--service-save-root',('"'+$run+'"'),
        '--service-save-report',('"'+$report+'"'),'-logFile',('"'+$log+'"'))
    if(!$p.WaitForExit(90000)){Stop-Process -Id $p.Id;throw "Timeout $stage"}
    if($p.ExitCode -or !(Test-Path $report)){
        Select-String -Path $log -Pattern 'Exception:|Error:'|Select-Object -First 3|ForEach-Object {$_.Line}|Write-Host
        throw "See $log"
    }
    $data=Get-Content $report -Raw|ConvertFrom-Json
    if(!$data.allPassed){throw $stage}
    Write-Host "$stage $($data.checks.Count)"
}
function Test-Settlement($folder,$stage,$format,$generation,$fees){
    $run="$root/$folder"
    $file=(Get-FileHash "$run/package/manifest.json").Hash.ToLowerInvariant()+'.json'
    if($format -eq 4){$file="format4/$file"}
    $before=Get-Content "$run/$file" -Raw|ConvertFrom-Json
    Invoke-Stage $folder $stage
    $after=Get-Content "$run/$file" -Raw|ConvertFrom-Json
    if($after.format_version -ne $format -or $after.generation -ne ($generation+1) -or $after.active.Count -or
       ($after.receipts.fee -join ',') -ne $fees -or $after.receipts[-1].id -ne $before.active[0].id){throw "Ledger $folder"}
    $log=Get-Content "$run/$stage.log" -Raw
    $prefix="ServiceReplace format=$format operation=settle generation=$generation target=$($generation+1)"
    foreach($expected in '0 hresult=0x80070497 delayMs=10 result=retry','1 hresult=0x80070497 delayMs=20 result=retry',
        '2 hresult=0x80070497 delayMs=40 result=retry','3 hresult=0x80070497 delayMs=0 result=failed',
        '0 hresult=0x80070498 delayMs=0 result=failed','1 hresult=0x80070020 delayMs=0 result=success',
        '1 hresult=0x80070497 delayMs=0 result=success','3 hresult=0x80070497 delayMs=0 result=success'){
        if(!$log.Contains("$prefix retries=$expected")){throw "$folder missing diagnostic: $expected"}
    }
    if($log -notmatch 'result=aborted-original' -or $log -notmatch 'result=aborted-temp'){throw 'Missing abort reason'}
    [pscustomobject]@{format=$format;generation=$after.generation;fees=$fees;id=$after.receipts[-1].id;diagnostics='OK'}
}
$rows=@(
    Test-Settlement v2 g6-replace 3 19 '700,0,80'
    foreach($stage in 'before','exit','start','read','finish'){Invoke-Stage v3 "i5-$stage"}
    Test-Settlement v3 i5-replace 4 10 '80'
    Invoke-Stage v3 i5-paid
)
if((Get-FileHash "$fixture/$name").Hash -ne $inputHash){throw 'Source changed'}
$rows|Export-Csv "$root/results.csv"
$rows|Format-Table

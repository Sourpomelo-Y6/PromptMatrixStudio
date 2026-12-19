#requires -Version 7.0
# Run in a fresh pwsh process. All session assets are in memory.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$out=Join-Path $repo ('TestResults/Balance7F-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $out | Out-Null
Write-Output $out
$baseline=Import-Csv (Join-Path $repo 'Docs/Stage7DResults/balance.csv') | Where-Object Model -eq TunedLimited
if ($baseline.Count -ne 14) { throw 'Expected 14 reference rows' }
$runtime=Join-Path $repo 'UnityGame/Assets/PromptMatrixGame/Runtime'
$sources='NormalPlayHeartTrial.cs','NormalPlayScoreTrial.cs','NormalPlayBalance.cs','NormalPlayBalance7F.cs' |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
Add-Type -Path ($sources+@("$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs")) -CompilerOptions '/define:DEBUG','/optimize-'
$OpenChance=50; $OpenMin=65; $CaptureMin=80; $Timing='After'
$details=@()
$orders=@()
$summary=foreach ($matched in $false,$true) {
    $Affinity=[switch]$matched
    . (Join-Path $PSScriptRoot 'InitializeNormalPlayHeartTrial.ps1')
    $trial.DiminishingMatch=$true
    $trial.Actions[2][3]=15
    $reference=[Trial7D.Balance]::new($trial,$matched)
    foreach ($style in [Enum]::GetValues([Trial7D.Style])) {
        $old=@($baseline | Where-Object { $_.Policy -eq $style.ToString() -and $_.Affinity -eq $matched.ToString() })
        if ($old.Count -ne 1) { throw "Reference $style $matched" }
        foreach ($n in 10000,100000) {
            $result=[Trial7F.Replay]::Measure($reference,$style,$matched,$n)
            $row=$result.Item1
            $d=$result.Item2
            if ($n -eq 10000) {
                foreach ($key in $old[0].PSObject.Properties.Name) {
                    if ($key -ne 'Model' -and [string]$row.$key -cne $old[0].$key) {
                        throw "$matched $style $key $($row.$key) vs $($old[0].$key)"
                    }
                }
            }
            $details+=($d | Select-Object * -ExcludeProperty Orders)
            $orders+=@($d.Orders.GetEnumerator() | Sort-Object @{Expression='Value';Descending=$true},Key | ForEach-Object {
                [pscustomobject]@{Affinity=$matched;Policy=$row.Policy;Samples=$n;Order=$_.Key;Visits=$_.Value}
            })
            $row
        }
    }
}
$summary | Export-Csv (Join-Path $out 'balance.csv')
$details | Export-Csv (Join-Path $out 'details.csv')
$orders | Export-Csv (Join-Path $out 'orders.csv')
foreach ($name in 'balance.csv','details.csv','orders.csv') {
    $saved=Get-Content (Join-Path $repo "Docs/Stage7FResults/$name")
    $actual=Get-Content (Join-Path $out $name)
    if ($actual.Count -ne $saved.Count) { throw "Unexpected row count in $name" }
    for ($i=0;$i -lt $actual.Count;$i++) {
        if ($actual[$i] -cne $saved[$i]) { throw "Unexpected $name line $($i+1). Review $out" }
    }
}
"Verified 14 reference rows, $($summary.Count) rows total, $(($details | Measure-Object Turns -Sum).Sum) turns"

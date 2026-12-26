#requires -Version 7
param(
    [Parameter(Mandatory)][ValidatePattern('^1[23]I-year-[0-9a-f]{32}$')][string]$Daily,
    [Parameter(Mandatory)][ValidatePattern('^1[23]IP-[0-9a-f]{12}$')][string]$Player,
    [Parameter(Mandatory)][ValidatePattern('^12I-balance-[0-9a-f]{32}$')][string]$Balance,
    [Parameter(Mandatory)][ValidatePattern('^12I-regression-[0-9a-f]{32}$')][string]$Regression
)
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$equipment=$Daily.StartsWith('13I-')
if ($equipment -ne $Player.StartsWith('13IP-')) { throw 'Different rule versions' }
$actual=Get-Content "$results/$Daily/year.csv"
$expected=Get-Content "$results/$Player/year.csv"
foreach ($run in $Daily,$Player) {
    if ((Get-Content "$results/$run/result.txt" -Raw) -notmatch '^PASS days=365 visits=2737 ') { throw "Incomplete $run" }
}
if ($actual.Count -ne 366 -or $expected.Count -ne 366) { throw 'Year incomplete' }
foreach ($i in 0..365) {
    if ($actual[$i] -cne $expected[$i]) { throw "Daily mismatch at $i" }
}
$rows=$actual | ConvertFrom-Csv
$cash=2500
foreach ($i in 1..365) {
    $r=$rows[$i-1]
    $expense=300+[long]$r.Retainers+[long]$r.Wages+[long]$r.Hiring+[long]$r.Purchase+[long]$r.Maintenance
    $cash+=[long]$r.Sales-$expense
    if ($r.Day -ne "$i" -or $cash -ne [long]$r.Balance -or [long]$r.Net -ne [long]$r.Sales-$expense -or
        [int]$r.Visits -ne ([int]$r.Done+[int]$r.Timeout+[int]$r.Full+[int]$r.Closing) -or !$r.Detail) { throw "Ledger $i" }
    $purchase=500*[int]($i -eq 2)
    $maintenance=50*[int]($i -ge 2)
    if ($equipment) {
        $purchase+=1800*[int]($i -eq 10)+3000*[int]($i -eq 15)+800*[int]($i -eq 20)
        $maintenance+=20*[int]($i -ge 10)+20*[int]($i -ge 15)+5*[int]($i -ge 20)
    }
    if ([int]$r.Hiring -ne (3000*[int]($i -eq 3)) -or [int]$r.Purchase -ne $purchase -or
        [int]$r.Maintenance -ne $maintenance -or [int]$r.Retainers -ne (120+30*[int]($i -ge 3))) {
        throw "Costs $i"
    }
}
$dailyCounts=(Get-Content "$results/$Daily/result.txt" -Raw)
if ($dailyCounts -notmatch 'diskOperations=(\d+) generation=(\d+)' -or [int]$Matches[1]+1 -ne [int]$Matches[2]) {
    throw 'Missing disk operations'
}
$timings=Import-Csv "$results/$Player/timings.csv"
foreach ($day in 30,100,365) {
    foreach ($operation in 'Reload','AdvanceSave','Analysis','SwitchUI') {
        $sample=@($timings | Where-Object { $_.Day -eq "$day" -and $_.Operation -eq $operation })
        if ($sample.Count -ne 1 -or [long]$sample[0].Bytes -le 0 -or [double]$sample[0].MedianMs -le 0 -or
            [double]$sample[0].MaxMs -lt [double]$sample[0].MedianMs) { throw "Timing $day $operation" }
    }
}
$groups=Import-Csv "$results/$Balance/balance.csv" | Group-Object Assets,Target
if ($groups.Count -ne 12) { throw 'Missing scenarios' }
$summary=foreach($group in $groups) {
    $g=$group.Group
    if (($g.Seed|Sort-Object -Unique).Count -ne 3 -or $g.Count -ne 3 -or
        ($g | Where-Object { $_.Days -ne 365 -or $_.BlockedDay -ne 0 -or $_.FinalStaff -ne $_.Target })) {
        throw "Non-completing scenario $($group.Name)"
    }
    [pscustomobject]@{
        Assets=$g[0].Assets; Staff=$g[0].Target
        MeanBalance=[math]::Round(($g|Measure-Object Balance -Average).Average)
        MeanDone=[math]::Round(($g|Measure-Object Done -Average).Average,1)
        MinRest=($g|Measure-Object Recovery -Minimum).Minimum
        MaxRest=($g|Measure-Object Recovery -Maximum).Maximum
        Deferred=($g|Measure-Object Deferred -Sum).Sum
    }
}
$logs=Get-ChildItem "$results/$Regression" -Filter '*.log' -File
if ($logs.Count -ne 22 -or (Get-Content "$results/$Regression/results.txt").Count -ne 22) {throw 'Incomplete regression'}
foreach ($log in $logs) {
    if (!(Select-String $log.FullName -Pattern 'PASS') -or (Select-String $log.FullName -Pattern 'Exception:')) {
        throw "Check $log"
    }
}
$summary | Export-Csv "$results/$Balance/summary.csv"
$summary | Format-Table
Write-Host "PASS 365 days identical, closing $cash, 36 balance runs, 22 regression logs"

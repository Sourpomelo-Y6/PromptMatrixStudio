#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^11H-balance-[0-9a-f]{32}$')][string]$Run)
$ErrorActionPreference='Stop'
$root=Join-Path (Split-Path $PSScriptRoot -Parent) "TestResults/$Run"
$days=Import-Csv "$root/days.csv"
$waiting=Import-Csv "$root/waiting.csv"
$windows=Import-Csv "$root/windows.csv"
function SumColumn($rows,$field){ ($rows | Measure-Object $field -Sum).Sum }
if($days.Count -ne 19800 -or (SumColumn $days Visits) -ne 148500 -or
    $waiting.Count -ne 360 -or $windows.Count -ne 720){throw 'Incomplete run'}
$waiting | Group-Object Seats,Mode,Policy | ForEach-Object {
    $r=$_.Group[0]
    $v=@($_.Group.Gain | ForEach-Object {[int]$_} | Sort-Object)
    if($v.Count -ne 30){throw 'Unpaired seeds'}
    [pscustomobject]@{Seats=$r.Seats;Mode=$r.Mode;Policy=$r.Policy;Wins=@($v|Where-Object {$_ -gt 0}).Count
        Losses=@($v|Where-Object {$_ -lt 0}).Count;Min=$v[0];Median=($v[14]+$v[15])/2;Max=$v[-1]}
} | Export-Csv "$root/waiting-summary.csv"
$windows | Group-Object Staff,Waiting | ForEach-Object {
    $w=$_.Group
    $v=@($w.ExtraSales | ForEach-Object {[int]$_} | Sort-Object)
    if($v.Count -ne 180){throw 'Missing windows'}
    $summary=[ordered]@{Staff=$w[0].Staff;Waiting=$w[0].Waiting;Added=SumColumn $w Added
        Min=$v[0];Median=($v[89]+$v[90])/2;Max=$v[-1];Total=SumColumn $w ExtraSales}
    foreach($cost in 0,500,1000,1500,2000){
        $summary["Pass$cost"]=@($w|Where-Object {[int]$_.Improved -ge 2 -and [int]$_.Added -gt 0 -and
            [int]$_.ExtraSales -gt $cost -and [int]$_.VsFourStaff -gt $cost}).Count
    }
    [pscustomobject]$summary
} | Export-Csv "$root/seat-summary.csv"
$days | Where-Object { $_.Staff -eq 4 -and $_.Seats -ne 5 -and $_.Weighted -eq 'True' -and
    ($_.Policy -eq 'None' -or $_.Mode -eq 'Fixed') } | Group-Object Seats,Policy,Kind | ForEach-Object {
    $g=$_.Group
    $summary=[ordered]@{Seats=$g[0].Seats;Policy=$g[0].Policy;Kind=$g[0].Kind;Days=$g.Count}
    foreach($field in 'Visits','Completed','Full','Timeout','Closing','Sales','Net'){$summary[$field]=SumColumn $g $field}
    [pscustomobject]$summary
} | Export-Csv "$root/kinds.csv"
Get-Content "$root/seat-summary.csv","$root/waiting-summary.csv"

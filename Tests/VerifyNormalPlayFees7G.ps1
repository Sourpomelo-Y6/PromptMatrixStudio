#requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$out=Join-Path $repo ('TestResults/Fees7G-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $out | Out-Null
Write-Host $out
$r=Join-Path $repo 'UnityGame/Assets/PromptMatrixGame/Runtime'
Add-Type -Path @("$r/NormalPlaySession.cs","$r/NormalPlaySessionV2.cs","$PSScriptRoot/NormalPlayFees7G.cs") -CompilerOptions '/define:DEBUG','/optimize-'
$base=Import-Csv "$repo/Docs/Stage7FResults/balance.csv" | Where-Object Count -eq 100000
$rows=foreach ($a in $false,$true) {
    foreach ($p in 'Match','Intense','Direct','Alternate','Recover','Special','Adaptive','Stop','Delay','Cut1','Cut2','Cut3','Cut4') {
        $x=[Trial7G.Fees]::Run($p,$a,100000)
        if ($x.None+$x.Single+$x.Separate+$x.Together -ne $x.Count -or
            $x.NoneB+$x.SingleB+$x.SeparateB+$x.TogetherB -ne $x.B -or
            $x.Below40+$x.From40+$x.From60+$x.From80 -ne $x.Count -or
            $x.B-$x.A -ne 100*$x.From80) { throw "Totals $p $a" }
        if ($p -notin 'Stop','Delay','Cut1','Cut2','Cut3','Cut4') {
            $old=@($base | Where-Object { $_.Policy -eq $p -and $_.Affinity -eq "$a" })
            if ($old.Count -ne 1) { throw "Reference $p $a" }
            foreach ($k in 'Turns','Points','Below40','From80','Refused','Manual','Exhausted') {
                $col=@{Points='Satisfaction';Below40='LowScore';From80='HighScore'}[$k]
                if (!$col) { $col=$k }
                $v=if ($k -in 'Turns','Points') { [math]::Round($x.$k/$x.Count,4) } else { $x.$k/1000 }
                if ($v -ne [double]$old[0].$col) { throw "$p $a $k $v vs $($old[0].$col)" }
            }
        }
        $x
    }
}
$rows | Export-Csv "$out/fees.csv"
if ((Get-Content "$out/fees.csv" -Raw).TrimEnd().Replace("`r","") -cne
    (Get-Content "$repo/Docs/STAGE_7G_FEES.csv" -Raw).TrimEnd().Replace("`r","")) { throw "Changed fee results" }
"Verified $($rows.Count) conditions, $(($rows | Measure-Object Turns -Sum).Sum) turns"

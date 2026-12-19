#requires -Version 7.0
[CmdletBinding()]
param([ValidateRange(1,100000)][int]$Count=5000)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=Split-Path $PSScriptRoot -Parent
$r="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
$root="$repo/TestResults/I3-$([guid]::NewGuid().ToString('N').Substring(0,12))"
New-Item -ItemType Directory $root | Out-Null
Write-Host $root
Add-Type -Path "$r/NormalPlaySession.cs","$r/NormalPlaySessionV2.cs","$r/NormalPlaySessionV3.cs","$PSScriptRoot/NormalPlayBalance7I.cs" -CompilerOptions '/define:DEBUG','/optimize-'
$rows=foreach($pair in @(@(5,8),@(10,14),@(10,16),@(10,17),@(10,18),@(20,32))){
    $limit,$energy=$pair
    foreach($affinity in $false,$true){
        foreach($policy in 'Match','Intense','Recover','Special','Cut'){
            $modes=if($limit -eq 5){'None'}elseif($policy -eq 'Cut'){'None','Max'}else{'None','Once','Twice','Max'}
            foreach($mode in $modes){
                $x=[Trial7I.Balance]::Run($limit,$energy,$affinity,$policy,$mode,$Count)
                if($x.Moves+$x.Switches -ne $x.Turns -or $x.Manual+$x.Complete+$x.Down+$x.Refusal+$x.Stamina+$x.Burden -ne $Count -or
                    $x.Below40+$x.From40+$x.From60+$x.From80 -ne $Count){throw 'Totals'}
                $x | Select-Object *,@{n='FeePerTurn';e={[math]::Round($_.Revenue/$_.Turns,3)}}
            }
        }
    }
}
if($rows.Count -ne 190){throw 'Scenario matrix'}
$rows | Export-Csv "$root/balance.csv"
if($Count -eq 5000){
    $expected=Import-Csv "$repo/Docs/Stage7IBalance.csv"
    if($expected.Count -ne $rows.Count){throw 'Reference size'}
    for($i=0;$i -lt $rows.Count;$i++){
        foreach($key in $rows[$i].PSObject.Properties.Name){
            if([string]$rows[$i].$key -cne $expected[$i].$key){throw "Balance mismatch row $i field $key"}
        }
    }
    Write-Host 'Matched Stage7IBalance.csv'
}
"$($rows.Count) rows, $($rows.Count*$Count) visits, $(($rows|Measure-Object Turns -Sum).Sum) turns"

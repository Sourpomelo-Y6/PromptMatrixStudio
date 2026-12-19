#requires -Version 7.0
using namespace PromptMatrixGame.Rules
param([ValidateSet('Source','Wpf','Unity','Player')][string]$Target='Source')
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo = Split-Path $PSScriptRoot -Parent
if ('PromptMatrixGame.Rules.NormalPlayRulesV2' -as [type]) { throw 'Run in a fresh pwsh process' }
if ($Target -eq 'Source') {
    $runtime = Join-Path $repo 'UnityGame/Assets/PromptMatrixGame/Runtime'
    Add-Type -Path @("$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs") -CompilerOptions '/define:DEBUG','/optimize-'
} else {
    $path = if ($Target -eq 'Wpf') { 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll' }
        elseif ($Target -eq 'Player') { 'TestResults/UnityBuild/Latest/PromptMatrixGame_Data/Managed/Assembly-CSharp.dll' }
        else { 'UnityGame/Library/ScriptAssemblies/Assembly-CSharp.dll' }
    $assembly = [Reflection.Assembly]::LoadFrom((Join-Path $repo $path))
    if ([NormalPlayRulesV2].Assembly -ne $assembly) { throw 'Wrong target' }
}
function Require-Rule([bool]$ok,[string]$label) { if (!$ok) { throw "$Target failed: $label" } }

# The in-memory fixture exposes 4 x 6 cells, without reading any user package.
$actions = [string[]]@('move_directly','match_partner','move_intensely','feint_stop')
$direct,$match,$intense,$feint = $actions
$hasCell = [Func[string,string,bool]]{ $true }
$loader = [Func[string,string,int,NormalPlayAsset]]{
    param($action,$reaction,$visit)
    [NormalPlayAsset]::new("$action/$reaction/$visit",'mock.png','台詞','描写')
}
function New-Game([uint32]$seed,$cells=$hasCell,$load=$loader) {
    [NormalPlaySessionV2]::new([string[]]@('A'),[string[]]@('B'),$actions,$cells,$load,$seed,$false)
}
function Invoke-Move($game,$action,$expect='None',$number=$game.State.Turns) {
    $before=$game.State
    $turn=$null; $reason=[ActionBlockV2]::None; $msg=''
    $ok=$game.TryPlay($action,$number,[ref]$turn,[ref]$reason,[ref]$msg)
    Require-Rule ($reason.ToString() -eq $expect -and $ok -eq ($expect -eq 'None')) "$action $expect got $reason $msg"
    if (!$ok) {
        Require-Rule ($null -eq $turn -and $game.State -eq $before -and $game.History.Count -eq $before.Turns) 'rollback'
        return
    }
    Require-Rule ($turn.Before -eq $before -and $turn.After -eq $game.State -and $game.History[-1] -eq $turn) 'commit'
    return $turn
}
# Re-run the pinned v1 contracts against the selected assembly.
$v1 = Get-Content (Join-Path $PSScriptRoot 'NormalPlayCases.json') -Raw | ConvertFrom-Json
foreach ($case in $v1.scenarios) {
    $pref = if ($case.matches) {'A'} else {'B'}
    $legacy=[NormalPlaySession]::new([string[]]@('A'),[string[]]@($pref),$actions,$hasCell,$loader,$case.stamina,1077)
    foreach ($e in $case.turns) {
        $t=$null; $err=''
        $ok=$legacy.TryPlay($e.action,$legacy.History.Count,[ref]$t,[ref]$err)
        Require-Rule ($ok -and $t.Draw.Roll -eq $e.roll -and $t.Draw.NormalWeight -eq $e.weight -and
            $t.Draw.ReactionId -eq $e.reaction -and $legacy.Seed -eq $e.seed -and $legacy.Stamina -eq $e.remaining -and
            $legacy.End.ToString() -eq $e.end) $case.name
    }
    if ($case.manual) { Require-Rule ($legacy.TryEnd($legacy.History.Count) -and $legacy.End -eq 'Manual') 'v1 manual' }
}
foreach ($b in $v1.boundaries) {
    try { $id=[NormalPlayRules]::SelectReaction($b.roll,$b.normal,$b.confused) }
    catch [IO.InvalidDataException] { $id='' }
    Require-Rule ($id -eq $b.reaction) 'v1 boundary'
}
$fixture=Get-Content (Join-Path $PSScriptRoot 'NormalPlayV2Cases.json') -Raw | ConvertFrom-Json
foreach ($case in $fixture.cases) {
    $g=New-Game $case.seed
    for ($i=0; $i -lt $case.order.Length; $i++) {
        $t=Invoke-Move $g $actions['DMIF'.IndexOf($case.order[$i])]
        $s=$t.After
        $actual=$t.ReactionId,$s.Stamina,$s.Intimacy,$s.Excitement,$s.Burden,$s.Seed
        Require-Rule (($actual -join ',') -eq ($case.steps[$i] -join ',')) "$($case.order) step $i"
        if ($s.RecoveryOnly) { Invoke-Move $g $direct RecoveryOnly }
    }
    Require-Rule ($g.State.End.ToString() -eq $case.end -and !$g.TryEnd($g.State.Turns)) $case.order
    $points=$null
    $adjustment=@{TurnLimit=0;Refusal=-12;Burden=-15;Down=-20;Stamina=-8}
    Require-Rule ($g.TryScore($s.Turns,[ref]$points) -and $points.Ending -eq $adjustment[$case.end]) "ending $($case.end)"
    if ($case.end -eq 'Down') { Require-Rule ($points.Raw -eq -12 -and $points.Total -eq 0 -and $points.Fee -eq 400) 'lower clamp' }
    Invoke-Move $g $match Ended
}
$g=[NormalPlaySessionV2]::new([string[]]@('A'),[string[]]@('A'),$actions,$hasCell,$loader,[uint32]::MaxValue)
Require-Rule ($g.State.Matches -and $g.AvailableActions.Count -eq 4) 'matched fixture'
$first=Invoke-Move $g $direct
Require-Rule ($first.After.Seed -eq 1012239698 -and $first.Roll -eq 24 -and $first.Weights[1] -eq 25) 'uint max'
$g=New-Game 0
foreach ($a in $intense,$intense,$intense,$match) { $null=Invoke-Move $g $a }
Invoke-Move $g $intense Stamina
$null=Invoke-Move $g $match
Require-Rule ($g.State.Turns -eq 5 -and $g.State.End -eq 'Stamina') 'final stamina'
$partial=[Func[string,string,bool]]{ param($a,$r) $a -ne 'move_intensely' -or $r -ne 'down' }
$g=New-Game 0 $partial
Require-Rule ($g.AvailableActions.Count -eq 3) 'partial fixture'
Invoke-Move $g $intense MissingCells
Invoke-Move $g 'capture_heart' Unknown
Invoke-Move $g $direct Stale 1
Require-Rule ($g.TryEnd(0) -and $g.State.End -eq 'Cancelled') 'cancel'
Require-Rule (!$g.TryScore(0,[ref]$points) -and $null -eq $points) 'no cancellation score'
$fee=1
Require-Rule ($g.TryGetFee(0,[ref]$fee) -and $fee -eq 0 -and !$g.TryGetFee(1,[ref]$fee)) 'cancelled fee'
foreach ($band in @(@(0,400),@(39,400),@(40,500),@(59,500),@(60,600),@(79,600),@(80,700),@(100,700))) {
    Require-Rule ([NormalPlayScoreV2]::FeeBand($band[0]) -eq $band[1]) "band $band"
}
foreach ($bad in -1,101) {
    try { [NormalPlayScoreV2]::FeeBand($bad); throw 'Invalid score accepted' } catch [ArgumentOutOfRangeException] {}
}
try { New-Game 0 ([Func[string,string,bool]]{ $false }); throw 'Empty fixture accepted' } catch [IO.InvalidDataException] {}
$g=New-Game 1950
$null=Invoke-Move $g $direct
Require-Rule ($g.State.RecoveryOnly -and $g.TryEnd(1) -and $g.State.End -eq 'Manual') 'manual during recovery'
$attempts=[Collections.Generic.List[string]]::new()
$flaky=[Func[string,string,int,NormalPlayAsset]]{
    param($a,$r,$n)
    $attempts.Add("$a/$r/$n")
    if ($attempts.Count -eq 1) {
        if ($g.TryEnd(0) -or $g.Check($a) -ne 'Busy') { throw 'Reentrant input' }
        return $null
    }
    $loader.Invoke($a,$r,$n)
}
$g=New-Game 0 $hasCell $flaky
Invoke-Move $g $match AssetFailure
$null=Invoke-Move $g $match
Invoke-Move $g $match Stale 0
$null=Invoke-Move $g $match
Require-Rule ($attempts[0] -eq $attempts[1] -and $attempts[2] -eq 'match_partner/normal/1') 'candidate retry'

# Inject boundary states only in tests, without adding a production state override.
$ctor=[NormalPlayStateV2].GetConstructors('Instance,NonPublic')[0]
$advance=[NormalPlayRulesV2].GetMethod('Advance',[Reflection.BindingFlags]'Static,NonPublic')
function New-Boundary($burden,$stamina=8,$turns=0,$last='',$prior='',$reaction='normal',$intimacy=0,$excitement=0,$used=$false,$seed=0,$captured=$false,$opened=$false) {
    $ctor.Invoke(@($false,[uint32]$seed,$turns,$stamina,$intimacy,$excitement,$burden,$last,$prior,$reaction,$used,[NormalPlayEndV2]::None,$captured,$opened))
}
function Get-After($state,$action,$reaction) {
    $advance.Invoke($null,@($state,$action,$reaction,[uint32]1,$true,$null))
}
foreach ($n in 39,40) {
    $s=Get-After (New-Boundary ($n-25)) $direct 'refuse'
    Require-Rule ($s.Burden -eq $n -and $s.RecoveryOnly -eq ($n -eq 39) -and ($s.End -eq 'Refusal') -eq ($n -eq 40)) "recovery $n"
}
foreach ($pair in @(@('down',80,'Down'),@('refuse',80,'Burden'),@('refuse',20,'Refusal'),@('refuse',0,'Stamina'),@('normal',0,'Stamina'))) {
    $s=Get-After (New-Boundary $pair[1] 1 4) $direct $pair[0]
    Require-Rule ($s.End.ToString() -eq $pair[2]) "priority $pair"
}
Require-Rule ((Get-After (New-Boundary 0 2 4) $direct 'refuse').End -eq 'TurnLimit') 'last recovery'
Require-Rule ((Get-After (New-Boundary 0 8 0 $match $match 'normal' 98 0) $match 'confused').Intimacy -eq 98) 'clamp once'
Require-Rule ([NormalPlayRulesV2]::Check((New-Boundary 0 1),$intense) -eq 'Stamina') 'overspend'
foreach ($n in 19,20) {
    $s=New-Boundary $n 8 2 $match $match
    Require-Rule ([NormalPlayRulesV2]::DiminishingMatch($s) -eq ($n -eq 19)) 'diminishing'
}
foreach ($n in 99,100) {
    $s=Get-After (New-Boundary ($n-5)) $direct 'normal'
    Require-Rule ($s.Burden -eq $n -and ($s.End -eq 'Burden') -eq ($n -eq 100)) "burden end $n"
}
$afterConfusion=New-Boundary 0 3 2 $match $match 'confused'
Require-Rule (([NormalPlayRulesV2]::Weights($afterConfusion,$match) -join ',') -eq '55,40,5,4,1,0' -and
    [NormalPlayRulesV2]::FeintStatus($afterConfusion) -eq 'Blocked') 'after confusion'
foreach ($n in 39,40,69,70) {
    $s=New-Boundary $n 3 2 $direct $direct
    $w=[NormalPlayRulesV2]::Weights($s,$feint)
    $expected=if ($n -lt 40) {'45,10,55,11,4,0'} elseif ($n -lt 70) {'45,10,15,41,14,0'} else {'45,10,15,41,34,15'}
    Require-Rule (($w -join ',') -eq $expected) "burden $n"
}
foreach ($n in 0,1) {
    $s=New-Boundary 0 (3-$n) 2 $feint $feint 'normal' (39+$n) (49+$n)
    $w=[NormalPlayRulesV2]::Weights($s,$feint)
    $expected=if (!$n) {'45,10,5,46,14,0'} else {'45,25,20,56,19,0'}
    Require-Rule (($w -join ',') -eq $expected) 'repeated feint thresholds'
}
foreach ($a in $actions) {
    foreach ($s in @((New-Boundary 70 2),(New-Boundary 0 3 2 $match $match 'confused'))) {
        $w=[NormalPlayRulesV2]::Weights($s,$a)
        $roll=0
        for ($r=0;$r -lt 6;$r++) {
            for ($k=0;$k -lt $w[$r];$k++) {
                Require-Rule ([NormalPlayRulesV2]::SelectReaction($w,$roll) -eq [NormalPlayRulesV2]::Reactions[$r]) 'draw interval'
                $roll++
            }
        }
    }
}

try { [NormalPlayRulesV2]::SelectReaction([int[]]@(0,0,0,0,0,0),0); throw 'Zero total accepted' }
catch [IO.InvalidDataException] {}
foreach ($roll in -1,100) {
    try { [NormalPlayRulesV2]::SelectReaction([int[]]@(55,15,10,18,2,0),$roll); throw 'Bad roll accepted' }
    catch [ArgumentOutOfRangeException] {}
}

$capture='capture_heart'
$all=[string[]]($actions+$capture)
foreach ($pair in @(@(79,40,2,'LowExcitement'),@(80,41,2,'HighBurden'),@(80,40,1,'Stamina'),@(80,40,2,'None'))) {
    $s=New-Boundary $pair[1] $pair[2] -excitement $pair[0]
    Require-Rule ([NormalPlayRulesV2]::Check($s,$capture).ToString() -eq $pair[3]) "capture $pair"
    Require-Rule (([NormalPlayRulesV2]::Weights($s,$capture) -join ',') -eq ([NormalPlayRulesV2]::Weights($s,$direct) -join ',')) 'borrow D'
}
foreach ($pair in @(@(64,30,256,$null),@(65,31,256,$null),@(65,30,256,49),@(65,30,212,50))) {
    $s=New-Boundary $pair[1] -intimacy $pair[0] -excitement 80 -seed $pair[2]
    $t=[NormalPlayRulesV2]::Preview($s,$capture)
    Require-Rule ($t.OpenRoll -eq $pair[3] -and $t.After.Opened -eq ($pair[3] -eq 49) -and
        $t.After.Captured -and $t.After.End -eq 'None' -and $t.IntimacyDelta -eq 0 -and
        $t.ExcitementDelta -eq 0 -and $t.BurdenDelta -eq 0 -and
        [NormalPlayRulesV2]::Check($t.After,$capture) -eq 'CaptureUsed') "opening $pair"
}
$s=New-Boundary 0 -intimacy 75 -excitement 80 -seed 1949
$t=[NormalPlayRulesV2]::Preview($s,$capture)
Require-Rule ($t.ReactionId -eq 'refuse' -and $t.SpecialId -eq 'capture_and_open' -and !$t.SpecialCounts -and
    $t.After.Opened -and $t.After.Captured -and $t.After.RecoveryOnly -and
    [NormalPlayRulesV2]::Check($t.After,$capture) -eq 'RecoveryOnly') 'refusal priority'
$s=Get-After (New-Boundary 0 -intimacy 90) $direct 'down'
Require-Rule ($s.Seed -eq 1 -and !$s.Opened) 'down skips opening'

$retry=[Collections.Generic.List[string]]::new()
$failCapture=[Func[string,string,int,NormalPlayAsset]]{
    param($a,$r,$n)
    if ($a -eq 'capture_heart') {
        $retry.Add("$a/$r/$n")
        if ($retry.Count -eq 1) { return $null }
    }
    $loader.Invoke($a,$r,$n)
}
$partialCapture=[Func[string,string,bool]]{param($a,$r) $a -ne 'capture_heart' -or $r -ne 'down'}
foreach ($seed in 387276917,48,1077) {
    foreach ($cells in $partialCapture,$hasCell) {
        $g=[NormalPlaySessionV2]::new([string[]]@('A'),[string[]]@('A'),$all,$cells,$failCapture,$seed)
        foreach ($a in $intense,$match,$intense,$match) { $fourth=Invoke-Move $g $a }
        if ($cells -eq $partialCapture) { Invoke-Move $g $capture MissingCells; continue }
        if ($seed -eq 387276917) { Invoke-Move $g $capture AssetFailure }
        $t=Invoke-Move $g $capture
        Require-Rule ($t.After.End -eq 'Stamina' -and $t.SpecialCounts) 'final capture'
        switch ($seed) {
            48 { Require-Rule ($fourth.OpenRoll -eq 37 -and $fourth.SpecialId -eq 'open_heart' -and
                $null -eq $t.OpenRoll -and $t.SpecialId -eq $capture -and $t.After.Opened) 'separate' }
            387276917 { Require-Rule ($fourth.OpenRoll -eq 97 -and $fourth.ReactionSeed -eq 3161163897 -and
                $fourth.After.Seed -eq 4195751812 -and $t.OpenRoll -eq 31 -and $t.After.Seed -eq 1362698070 -and
                $t.SpecialId -eq 'capture_and_open' -and $t.After.Intimacy -eq 80 -and $t.After.Excitement -eq 85 -and
                $t.After.Burden -eq 0 -and $retry[0] -eq $retry[1]) 'retry together' }
            1077 { Require-Rule (!$t.After.Opened -and $t.SpecialId -eq $capture) 'capture only' }
        }
    }
}
# Synthetic final burdens isolate integer rounding from the five-point action increments.
$scoreCtor=[NormalPlayScoreV2].GetConstructors('Instance,NonPublic') | Where-Object { $_.GetParameters().Length -eq 2 }
$finish=[NormalPlayStateV2].GetMethod('Finish',[Reflection.BindingFlags]'Instance,NonPublic')
$manual=New-Game 0
$null=Invoke-Move $manual $direct
Require-Rule (!$manual.TryScore(1,[ref]$points) -and $null -eq $points) 'unfinished'
Require-Rule ($manual.TryEnd(1) -and $manual.TryGetFee(1,[ref]$fee) -and $fee -eq 80 -and $manual.TryScore(1,[ref]$points) -and $points.Ending -eq -10) 'manual'
foreach ($pair in @(@(29,-10),@(30,-10),@(33,-10),@(34,-9),@(50,-5),@(69,-1),@(70,0),@(71,0),@(80,0))) {
    $state=$finish.Invoke((New-Boundary $pair[0] 7 1 $direct),@())
    $points=$scoreCtor.Invoke(@($state,$manual.History))
    Require-Rule ($points.Ending -eq $pair[1] -and $points.Burden -eq -[math]::Floor($pair[0]/5)) "manual $pair"
}
foreach ($seed in 387276917,601,547,48,1077) {
    $g=[NormalPlaySessionV2]::new([string[]]@('A'),[string[]]@('A'),$all,$hasCell,$loader,$seed)
    foreach ($a in $intense,$match,$intense,$match,$capture) { $lastTurn=Invoke-Move $g $a }
    $original=$g.State
    Require-Rule (!$g.TryScore(4,[ref]$points) -and $null -eq $points -and !$g.TryScore(6,[ref]$points)) 'unread or stale'
    Require-Rule ($g.TryScore(5,[ref]$points) -and $points.End -eq 'Stamina') "score $seed"
    Require-Rule (!$g.TryGetFee(4,[ref]$fee) -and $g.TryGetFee(5,[ref]$fee) -and $fee -eq $points.Fee) "fee $seed"
    $again=$null
    Require-Rule ($g.TryScore(5,[ref]$again) -and $again.Raw -eq $points.Raw -and $g.State -eq $original -and
        $g.History.Count -eq 5 -and $g.History[4] -eq $lastTurn) 'repeat without mutation'
    switch ($seed) {
        387276917 { Require-Rule ($points.Total -eq 96 -and $fee -eq 700 -and $points.Special -eq 18 -and $points.Ending -eq -2) 'together' }
        601 { Require-Rule ($lastTurn.SpecialId -eq 'capture_and_open' -and !$lastTurn.SpecialCounts -and
            $points.Total -eq 62 -and $fee -eq 600 -and $points.Special -eq 0 -and $points.Ending -eq -3) 'refused together' }
        547 { Require-Rule ($points.Raw -eq 101 -and $points.Total -eq 100) 'upper clamp' }
        48 { Require-Rule ($points.Special -eq 14 -and $points.Ending -eq -3) 'separate' }
        1077 { Require-Rule ($points.Special -eq 7) 'single' }
    }
}
# Independent 7-D reference with the adopted tuning.
function Test-Orders([bool]$specials) {
    $alphabet=if ($specials) { 'DMIFC' } else { 'DMIF' }
    $plans=[int][math]::Pow($alphabet.Length,5)
    $OpenMin=if ($specials) { 65 } else { 101 }
     $CaptureMin=80; $OpenChance=50; $Timing='After'
    foreach ($matched in $false,$true) {
        $Affinity=[switch]$matched
        . (Join-Path $PSScriptRoot 'InitializeNormalPlayHeartTrial.ps1')
        $trial.DiminishingMatch=$true
        $trial.Actions[2][3]=15
        for ($code=0;$code -lt $plans;$code++) {
            $order=''; $digits=$code
            for ($i=0;$i -lt 5;$i++) { $order+=$alphabet[$digits % $alphabet.Length]; $digits=[math]::Floor($digits/$alphabet.Length) -as [int] }
            $steps=$trial.Play($order,1077)
            $pref=if ($matched) {'A'} else {'B'}
            $game=[NormalPlaySessionV2]::new([string[]]@('A'),[string[]]@($pref),$all,$hasCell,$loader,1077,$specials)
            $s=$game.State
            $visits=@{}
            $used=$false; $limited=$false
            for ($i=0;$i -lt 5;$i++) {
                $action=$ids[[string]$order[$i]]
                if ($limited -and $action -ne $match) { Invoke-Move $game $action RecoveryOnly; break }
                if ($action -eq $capture) {
                    if ($s.Captured) { Invoke-Move $game $action CaptureUsed; break }
                    if ($s.Excitement -lt 80) { Invoke-Move $game $action LowExcitement; break }
                    if ($s.Burden -gt 40) { Invoke-Move $game $action HighBurden; break }
                }
                if ($i -ge $steps.Count) { Invoke-Move $game $action Stamina; break }
                $e=$steps[$i]; $v=$e.After
                $t=Invoke-Move $game $action
                $key="$action/$($e.Reaction)"
                $visit=[int]$visits[$key]
                Require-Rule ($t.Asset.CandidateId -ceq "$key/$visit") "candidate $matched $order $i"
                $visits[$key]=$visit+1
                $limited=$e.Reaction -eq 'refuse' -and !$used -and $v.Burden -lt 40
                $used=$used -or $limited
                $end=[Trial7D.ScoreTrial]::Reason($e,!$limited,5)
                if (!$end) { $end='None' }
                $next=$t.After
                Require-Rule ($t.SpecialId -ceq $e.Special -and $t.OpenRoll -eq $e.OpenRoll -and
                    $next.Opened -eq $v.Opened -and $next.Captured -eq $v.Captured -and
                    $t.ReactionSeed -eq ((1664525L*$s.Seed+1013904223L) % 4294967296L)) "special $matched $order $i"
                Require-Rule ($next.End.ToString() -eq $end -and $next.Seed -eq $e.Seed -and $t.ReactionId -eq $e.Reaction -and
                    $next.Turns -eq $i+1 -and $next.RecoveryUsed -eq $used -and $next.Stamina -eq $v.Stamina -and
                    $next.Intimacy -eq $v.Intimacy -and $next.Excitement -eq $v.Excitement -and $next.Burden -eq $v.Burden -and
                    $t.StaminaDelta -eq $v.Stamina-$s.Stamina -and $t.IntimacyDelta -eq $v.Intimacy-$s.Intimacy -and
                    $t.ExcitementDelta -eq $v.Excitement-$s.Excitement -and $t.BurdenDelta -eq $v.Burden-$s.Burden) "$matched $order step $i"
                $s=$next
                if ($end -ne 'None') {
                    for ($j=$i+1;$j -lt 5;$j++) { Invoke-Move $game $ids[[string]$order[$j]] Ended }
                    break
                }
            }
        }
    }
}
Test-Orders $false
Test-Orders $true
"$Target OK: v1 compatibility, v2 fixtures, retry, score and fee boundaries, specials, 2 x 1024 legacy and 2 x 3125 plans"

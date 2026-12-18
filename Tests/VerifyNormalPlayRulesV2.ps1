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
    [NormalPlaySessionV2]::new([string[]]@('A'),[string[]]@('B'),$actions,$cells,$load,$seed)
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
function New-Boundary($burden,$stamina=8,$turns=0,$last='',$prior='',$reaction='normal',$intimacy=0,$excitement=0,$used=$false) {
    $ctor.Invoke(@($false,[uint32]0,$turns,$stamina,$intimacy,$excitement,$burden,$last,$prior,$reaction,$used,[NormalPlayEndV2]::None))
}
function Get-After($state,$action,$reaction) {
    $advance.Invoke($null,@($state,$action,$reaction,[uint32]1))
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

# Independent 7-D reference: no opening roll, tuned M and I, stop at the first illegal input.
$OpenMin=101; $CaptureMin=80; $OpenChance=50; $Timing='After'
foreach ($matched in $false,$true) {
    $Affinity=[switch]$matched
    . (Join-Path $PSScriptRoot 'InitializeNormalPlayHeartTrial.ps1')
    $trial.DiminishingMatch=$true
    $trial.Actions[2][3]=15
    for ($code=0;$code -lt 1024;$code++) {
        $order=''
        for ($i=0;$i -lt 5;$i++) { $order+='DMIF'[($code -shr (2*$i)) -band 3] }
        $steps=$trial.Play($order,1077)
        $pref=if ($matched) {'A'} else {'B'}
        $game=[NormalPlaySessionV2]::new([string[]]@('A'),[string[]]@($pref),$actions,$hasCell,$loader,1077)
        $s=$game.State
        $visits=@{}
        $used=$false; $limited=$false
        for ($i=0;$i -lt 5;$i++) {
            $action=$ids[[string]$order[$i]]
            if ($limited -and $action -ne $match) { Invoke-Move $game $action RecoveryOnly; break }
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
"$Target OK: v1 compatibility, v2 fixtures, retry, boundaries and 2 x 1024 plans"

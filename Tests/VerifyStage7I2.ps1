#requires -Version 7.0
using namespace PromptMatrixGame.Rules
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$Id,
    [ValidateSet('Source','Wpf','Unity','Player')][string]$Target='Source'
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$runtime="$repo/UnityGame/Assets/PromptMatrixGame/Runtime"
if($Target -eq 'Source'){
    Add-Type -Path "$runtime/NormalPlaySession.cs","$runtime/NormalPlaySessionV2.cs","$runtime/NormalPlaySessionV3.cs"
}else{
    $path=switch($Target){
        Wpf {'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll'}
        Unity {'UnityGame/Library/ScriptAssemblies/Assembly-CSharp.dll'}
        Player {'TestResults/UnityBuild/Latest/PromptMatrixGame_Data/Managed/Assembly-CSharp.dll'}
    }
    $assembly=[Reflection.Assembly]::LoadFrom("$repo/$path")
    if([NormalPlaySessionV3].Assembly -ne $assembly){throw 'Wrong assembly'}
}
$package=Get-Content "$repo/TestResults/I1-$Id/A/package/manifest.json" -Raw | ConvertFrom-Json
$cells=@{}
foreach($scene in $package.scenes){
    if($scene.character_id -eq 'staff'){
        $cells["$($scene.interaction_type_id)/$($scene.action_id)/$($scene.reaction_id)"]=$scene.variants
    }
}
$missing=''
$fail=$false
$loads=0
$checks=0
$has=[Func[string,string,string,bool]]{
    param($id,$a,$r)
    $k="$id/$a/$r"
    $cells.ContainsKey($k) -and $k -ne $script:missing
}
$load=[Func[string,string,string,int,NormalPlayAsset]]{
    param($id,$a,$r,$visit)
    $script:loads++
    if($script:fail){return $null}
    $variants=$cells["$id/$a/$r"]
    $v=$variants[$visit % $variants.Count]
    [NormalPlayAsset]::new($v.id,$v.image,$v.dialogue.ja,'test')
}
function Assert-Rule($ok,$label){
    if(!$ok){throw "$Target failed: $label"}
    $script:checks++
}
function New-Session($seed=2,$limit=10,$stamina=16,$affinity=$false,$ids=$package.interaction_types.interaction_type_id){
    [NormalPlaySessionV3]::new([string[]]$ids,'A',$affinity,$seed,$limit,$stamina,$has,$load)
}
function Invoke-Action($g,$action){
    $cursor=$g.Cursor
    $result=$g.TryPlay($cursor,$action)
    Assert-Rule ($result -eq 'None') "$action $result"
    Assert-Rule ($g.TryPlay($cursor,$action) -eq 'Stale' -and !$g.TryChoose($g.Cursor) -and
        !$g.TryConfirmEnd($g.Cursor) -and $null -eq $g.Fee) 'Unread action'
    $read=$g.Cursor
    Assert-Rule ($g.TryRead($read) -and !$g.TryRead($read)) 'Read once'
}
function Invoke-Switch($g,$target){
    $before=$g.State
    $quote=$g.ManualFeeEstimate
    $count=$g.ActionCount
    $old=$g.InteractionId
    $n=$script:loads
    Assert-Rule ($g.TryChoose($g.Cursor)) 'Open choices'
    $cursor=$g.Cursor
    Assert-Rule ($g.TrySwitch($cursor,$target) -and !$g.TrySwitch($cursor,$target)) 'Commit once'
    $entry=$g.History[-1]
    Assert-Rule ($entry.Kind -eq 'Switch' -and $null -eq $entry.Action -and $entry.From -ceq $old -and
        $entry.To -ceq $target -and $g.InteractionId -ceq $target -and $entry.Before -eq $before -and
        $entry.After -eq $g.State -and $g.State.Turns -eq $before.Turns+1 -and
        $g.History.Count -eq $g.State.Turns -and $g.ActionCount -eq $count) 'Switch history'
    foreach($field in 'Seed','Stamina','Intimacy','Excitement','Burden','Matches','Opened','Captured','RecoveryUsed'){
        Assert-Rule ($before.$field -eq $g.State.$field) "Preserve $field"
    }
    Assert-Rule ($script:loads -eq $n -and $g.Phase -eq 'Unread' -and !$g.TryChoose($g.Cursor) -and
        $g.TryPlay($g.Cursor,'match_partner') -eq 'Busy' -and $null -eq $g.ManualFeeEstimate) 'No asset or action'
    Assert-Rule ($g.TryRead($g.Cursor) -and !$g.TryChoose($g.Cursor) -and $quote -eq $g.ManualFeeEstimate) 'Read switch'
}
$m='match_partner'
$d='move_directly'
$i='move_intensely'
$c='capture_heart'
$g=New-Session
Assert-Rule ($g.CheckSwitch('B') -eq 'FirstAction' -and !$g.TryChoose($g.Cursor)) 'First action'
Invoke-Action $g $m
$before=$g.State
Assert-Rule ($g.TryChoose($g.Cursor)) 'Choose'
$old=$g.Cursor
Assert-Rule (!$g.TrySwitch($old,'A') -and !$g.TrySwitch($old,'X') -and !$g.TrySwitch($old,'D')) 'Invalid targets'
Assert-Rule ($g.TryBack($old) -and $g.State -eq $before -and $g.History.Count -eq 1) 'Cancel choices'
Assert-Rule ($g.TryChoose($g.Cursor) -and !$g.TrySwitch($old,'B') -and $g.TryBack($g.Cursor)) 'Stale generation'
Invoke-Switch $g B
Invoke-Action $g $m
Invoke-Switch $g A
Invoke-Action $g $m
$ids=@($g.History | Where-Object Kind -eq Action | ForEach-Object {$_.Action.Asset.CandidateId})
Assert-Rule (($ids -join ',') -ceq 'A-match_partner-normal-1,B-match_partner-normal-1,A-match_partner-normal-2') 'A/B/A visits'
Assert-Rule ($g.ActionCount -eq 3 -and $g.Remaining -eq 5 -and $g.State.End -eq 'None') 'Past legacy limit'
Assert-Rule ($g.TryConfirmEnd($g.Cursor) -and !$g.TryChoose($g.Cursor) -and $g.TryBack($g.Cursor)) 'Back from end'
Invoke-Switch $g C
Assert-Rule ($g.CheckAction($i) -eq 'MissingCells') 'Restricted C'
$quote=$g.ManualFeeEstimate
Assert-Rule ($g.TryConfirmEnd($g.Cursor) -and $g.TryEnd($g.Cursor) -and $g.Fee -eq $quote -and
    $g.Fee -eq $g.Score.BaseFee*3/10 -and $g.Score.Turns -eq 6 -and !$g.TryChoose($g.Cursor)) 'Manual after switch'

$g=New-Session -ids @('A','D')
Invoke-Action $g $m
Assert-Rule (!$g.TryChoose($g.Cursor) -and $g.CheckSwitch('D') -eq 'MissingCells') 'No candidate'
$g=New-Session
Invoke-Action $g $m
Invoke-Action $g $m
Assert-Rule ([NormalPlayRulesV2]::DiminishingMatch($g.State) -and
    [NormalPlayRulesV2]::FeintStatus($g.State) -eq 'Prepared') 'Prepared'
Invoke-Switch $g B
Assert-Rule (![NormalPlayRulesV2]::DiminishingMatch($g.State) -and
    [NormalPlayRulesV2]::FeintStatus($g.State) -eq 'Unprepared') 'Break streak'
$g=New-Session 1950
Invoke-Action $g $d
Assert-Rule ($g.CheckSwitch('B') -eq 'RecoveryOnly' -and !$g.TryChoose($g.Cursor)) 'Recovery'
Invoke-Action $g $m
Invoke-Switch $g B
Assert-Rule ($g.State.RecoveryUsed) 'Recovery retained'

$g=New-Session 387276917 10 16 $true
foreach($action in $i,$m,$i,$m){Invoke-Action $g $action}
Invoke-Switch $g B
Invoke-Action $g $c
Assert-Rule ($g.State.Opened -and $g.State.Captured -and $g.History[-1].Action.SpecialId -eq 'capture_and_open') 'Together'
Invoke-Switch $g A
Assert-Rule ($g.CheckAction($c) -eq 'CaptureUsed' -and $g.TryConfirmEnd($g.Cursor) -and
    $g.TryEnd($g.Cursor) -and $g.Score.Special -eq 18) 'Special once'

$g=New-Session 2 5 8
foreach($n in 1..3){Invoke-Action $g $m}
Assert-Rule ($g.Remaining -eq 2 -and $g.CheckSwitch('B') -eq 'None') 'Two left'
Invoke-Switch $g B
Invoke-Action $g $m
Assert-Rule ($g.State.End -eq 'TurnLimit' -and $g.Fee -eq $g.Score.BaseFee) 'Natural end'
$g=New-Session 2 5 8
foreach($n in 1..4){Invoke-Action $g $m}
Assert-Rule ($g.CheckSwitch('B') -eq 'LastTurn' -and !$g.TryChoose($g.Cursor)) 'One left'
foreach($limit in 10,20){
    $g=New-Session 2 $limit ($limit*8/5)
    foreach($n in 1..$limit){Invoke-Action $g $m}
    Assert-Rule ($g.State.End -eq 'TurnLimit' -and $g.Remaining -eq 0 -and
        $g.Score.Turns -eq $limit -and $g.Fee -eq $g.Score.BaseFee) "Limit $limit"
}
foreach($r in [NormalPlayRulesV2]::Reactions){$cells["heavy/move_intensely/$r"]=$cells["A/move_intensely/$r"]}
$g=New-Session 2 10 2 $false @('A','heavy')
Invoke-Action $g $m
Assert-Rule ($g.CheckSwitch('heavy') -eq 'Stamina' -and !$g.TryChoose($g.Cursor)) 'Insufficient stamina'
$g=New-Session 2 20 32
$fail=$true
$cursor=$g.Cursor
Assert-Rule ($g.TryPlay($cursor,$m) -eq 'AssetFailure' -and $cursor -eq $g.Cursor -and
    $g.History.Count -eq 0 -and $g.State.Seed -eq 2) 'Failed read unchanged'
$fail=$false
Invoke-Action $g $m
Assert-Rule ($g.Remaining -eq 19 -and $g.TryChoose($g.Cursor)) 'Twenty turns'
$missing='C/match_partner/down'
$cells.Remove('C/move_directly/eager')
Assert-Rule (!$g.TrySwitch($g.Cursor,'C') -and $g.CheckSwitch('C') -eq 'MissingCells') 'Recheck six reactions'
$g.RequireReload()
Assert-Rule (!$g.TryChoose($g.Cursor) -and !$g.TrySwitch($g.Cursor,'B') -and !$g.TryConfirmEnd($g.Cursor)) 'Reload'
$g=New-Session
Assert-Rule ($g.TryConfirmEnd($g.Cursor) -and $g.TryEnd($g.Cursor) -and $null -eq $g.Score -and $g.Fee -eq 0) 'Cancellation'
# Stage 7-I-3: pin default rules and billing at the public session boundary.
foreach($case in @(@(0,'Burden',16,240),@(6,'Refusal',16,120),@(54,'Down',9,240))){
    $g=[NormalPlaySessionV3]::new([string[]]@('A'),'A',$false,$case[0],$has,$load)
    Assert-Rule ($g.InitialStamina -eq 17 -and $g.TurnLimit -eq 10) 'Default balance'
    while($g.Phase -eq 'Ready'){
        $action=if($g.State.RecoveryOnly -or $g.State.Stamina -lt 2){$m}else{$i}
        Invoke-Action $g $action
    }
    Assert-Rule ($g.State.End -eq $case[1] -and $g.Score.Total -eq $case[2] -and
        $g.Score.IsProrated -and $g.Fee -eq $case[3] -and
        $g.Score.FeeDetail.Contains("$($g.ActionCount)/10")) "Forced end $($case[1])"
}
foreach($limit in 10,20){
    $g=New-Session 2 $limit 17
    Invoke-Action $g $m
    Invoke-Switch $g B
    $quote=$g.ManualFeeEstimate
    Assert-Rule ($g.TryConfirmEnd($g.Cursor) -and $g.TryEnd($g.Cursor) -and $g.Fee -eq $quote -and
        $g.Fee -eq 400/$limit -and $g.Score.BilledActions -eq 1 -and $g.Score.Turns -eq 2) "Manual $limit"
}
$g=New-Session 2 10 1
Invoke-Action $g $m
Assert-Rule ($g.State.End -eq 'Stamina' -and !$g.Score.IsProrated -and $g.Fee -eq $g.Score.BaseFee) 'Stamina full price'
"$Target passed $checks checks"

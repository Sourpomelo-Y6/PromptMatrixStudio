#requires -Version 7.0
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$Id)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$root="$repo/TestResults/H2-$Id"
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path "$repo/PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll"
$rows=foreach($case in 'A','B','C','D','E'){
    $path="$root/$case/package/manifest.json"
    $hash=(Get-FileHash $path).Hash.ToLowerInvariant()
    $bill=(Get-Content "$root/$case/$hash.json" -Raw|ConvertFrom-Json).receipts[0]
    $demo=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new([uint32]$bill.initial_seed)
    if(!$demo.TryLoad($path)){throw $demo.Message}
    $name=if($bill.matches){'佐藤'}else{'田中'}
    $demo.SelectedCustomer=$demo.Customers|Where-Object Name -eq $name
    if(!$demo.TryStart() -or $demo.Rule2State.Matches -ne $bill.matches){throw "Start $case"}
    foreach($turn in $bill.turns){
        $move=if($turn.action -eq 'capture_heart'){$demo.CaptureAction}else{$demo.AvailableActions|Where-Object Id -eq $turn.action}
        if(!$demo.TryPlay($move)){throw $demo.Message}
        $t=$demo.HistoryV2[$demo.TurnCount-1].Turn
        if($t.After.Seed -ne $turn.seed -or $t.After.Stamina -ne $turn.stamina -or $t.ReactionId -ne $turn.reaction -or
            $t.Asset.CandidateId -ne $turn.candidate -or $t.After.RecoveryOnly -ne $turn.recovery_only){throw "Turn $case"}
        while($demo.IsShowingResult){if(!$demo.AdvanceResult()){throw 'Read'}}
    }
    if(!$demo.IsFinished -and !$demo.FinishSession()){throw "Finish $case"}
    if($case -eq 'B'){
        if($demo.Rule2State.End -ne 'Cancelled' -or $bill.satisfaction -ne -1 -or $bill.fee -ne 0){throw 'Cancel'}
    }elseif(!$demo.Rule2Prompt.Contains("満足度 $($bill.satisfaction)点　参考料金 $($bill.fee)円")){throw $demo.Rule2Prompt}
    [pscustomobject]@{Case=$case;Turns=$demo.TurnCount;Score=$bill.satisfaction;Fee=$bill.fee;End=$demo.Rule2State.End}
}
$rows|Export-Csv "$root/wpf.csv"
$rows

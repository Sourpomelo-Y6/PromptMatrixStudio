# Called by VerifyUnityRule2.ps1 with its isolated fixture and WPF assembly.
param([Parameter(Mandatory)][string]$Root, [switch]$CheckPlayer)
$ErrorActionPreference='Stop'
$expected=Join-Path $Root 'wpf.tsv'
if ($CheckPlayer) {
    $wpf=@(Get-Content $expected)
    $player=@(Get-Content (Join-Path $Root 'unity.tsv'))
    if (!$wpf.Count -or $wpf.Count -ne $player.Count) { throw 'Different visit lengths' }
    for ($n=0;$n -lt $wpf.Count;$n++) {
        if ($wpf[$n] -cne $player[$n]) { throw "Turn $n mismatch`n$($wpf[$n])`n$($player[$n])" }
    }
    $reactions=$player | ForEach-Object { ($_ -split "`t")[4] } | Sort-Object -Unique
    $ends=$player | ForEach-Object { ($_ -split "`t")[18] } | Where-Object { $_ -ne 'None' }
    if ($reactions.Count -ne 6 -or ($ends | Sort-Object -Unique).Count -ne 5 -or
        $ends.Count -ne @(Get-Content (Join-Path $Root 'routes.tsv')).Count -or
        !($player -match '候補2') -or !($player -match '候補3')) { throw 'Incomplete visit coverage' }
    $scores=@(Get-Content (Join-Path $Root 'wpf-scores.tsv'))
    $other=@(Get-Content (Join-Path $Root 'unity-scores.tsv'))
    if ($scores.Count -ne 20 -or $other.Count -ne $scores.Count) { throw 'Incomplete scores' }
    for ($i=0;$i -lt $scores.Count;$i++) {
        if ($scores[$i] -cne $other[$i]) { throw "Score mismatch $i $($scores[$i]) vs $($other[$i])" }
    }
    "WPF and Unity Player matched $($ends.Count) visits and $($wpf.Count) turns"
    return
}

$source=Join-Path $Root 'v2-single'
$ids=@{D='move_directly';M='match_partner';I='move_intensely';F='feint_stop';C='capture_heart'}
$cases=(Get-Content (Join-Path $PSScriptRoot 'NormalPlayV2Cases.json') -Raw | ConvertFrom-Json).cases
$scores=[Collections.Generic.List[string]]::new()
$engine=[PromptMatrixStudio.ViewModels.DemoPlayModel].GetField('sessionV2','Instance,NonPublic')
$routes=[Collections.Generic.List[string]]::new()
$rows=[Collections.Generic.List[string]]::new()
foreach ($folder in 'unmatched','matched','hearts-full') {
    $dest=Join-Path $Root $folder
    if ($folder -eq 'hearts-full') {
        $file=Join-Path $dest 'manifest.json'
        $plans=387276917,48,1077,601 | ForEach-Object { @{seed=$_;order='IMIMC'} }
    } else {
        Copy-Item -LiteralPath $source -Destination $dest -Recurse
        $file=Join-Path $dest 'manifest.json'
        $raw=Get-Content $file -Raw | ConvertFrom-Json
        if ($folder -eq 'matched') {
            $raw.features=@(@{feature_id='tea';name='Tea'})
            $raw.characters[0].feature_ids=@('tea')
            $raw.characters[1].preferred_feature_ids=@('tea')
        }
        # Three distinct variants make repeat visits observable.
        foreach ($scene in $raw.scenes) {
            foreach ($n in 2,3) {
                $extra=$scene.variants[0] | ConvertTo-Json -Depth 8 | ConvertFrom-Json
                $extra.id=[guid]::NewGuid().ToString('N')
                $extra.dialogue.ja+="（候補$n）"
                $scene.variants+=@($extra)
            }
        }
        $raw | ConvertTo-Json -Depth 20 | Set-Content $file
        $plans=$cases + @(@{seed=0;order='MMMMM'},@{seed=0;order='IMIMM'},@{seed=1077;order='DIMFM'})
    }
    foreach ($case in $plans) {
        $demo=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new([uint32]$case.seed)
        if (!$demo.TryLoad($file) -or !$demo.TryStart() -or !$demo.IsRuleV2 -or
            $demo.Rule2State.Matches -ne ($folder -ne 'unmatched')) { throw "$folder $($demo.Message)" }
        $route=@($folder,$case.seed)
        foreach ($code in $case.order.ToCharArray()) {
            if ($demo.IsFinished) { break }
            $id=$ids[[string]$code]
            $move=if ($code -eq 'C') { $demo.CaptureAction } else { $demo.AvailableActions | Where-Object Id -eq $id }
            if (!$demo.TryPlay($move)) { throw "$folder $($case.order) $id $($demo.Message)" }
            $route+=$id
            $entry=$demo.HistoryV2[$demo.TurnCount-1]
            $t=$entry.Turn
            $s=$t.After
            $rows.Add((($folder,$case.seed,$s.Turns,$t.ActionId,$t.ReactionId,
                $t.Before.Seed,$t.Roll,$s.Seed,$s.Stamina,$s.Intimacy,$s.Excitement,$s.Burden,
                $t.StaminaDelta,$t.IntimacyDelta,$t.ExcitementDelta,$t.BurdenDelta,
                $s.RecoveryOnly,$s.RecoveryUsed,$s.End,$t.Asset.CandidateId,$t.Asset.Dialogue,
                ($entry.Lines.Text -join '|'),$t.ReactionSeed,$t.OpenRoll,$t.SpecialId,$t.SpecialCounts,
                $t.AssetActionId,$t.AssetVisit,$s.Captured,$s.Opened) -join "`t"))
            while ($demo.IsShowingResult) { if (!$demo.AdvanceResult()) { throw 'Unread page' } }
        }
        if (!$demo.IsFinished) { throw "Incomplete $folder $($case.order)" }
        $points=$null
        if (!$engine.GetValue($demo).TryScore($demo.TurnCount,[ref]$points) -or
            !$demo.Rule2Prompt.Contains("満足度 $($points.Total)点　参考料金 $($points.Fee)円")) {
            throw "Score display $folder $($case.seed)"
        }
        $scores.Add((($folder,$case.seed,$points.Turns,$points.End,$points.Base,$points.Affinity,
            $points.Reactions,$points.Intimacy,$points.Excitement,$points.Burden,$points.Special,
            $points.Ending,$points.Raw,$points.Total,$points.BaseFee,$points.Fee) -join "`t"))
        $routes.Add(($route -join "`t"))
    }
}
if (!($rows -match '候補2')) { throw 'Missing repeated candidate' }
$routes | Set-Content (Join-Path $Root 'routes.tsv')
$rows | Set-Content $expected
$scores | Set-Content (Join-Path $Root 'wpf-scores.tsv')

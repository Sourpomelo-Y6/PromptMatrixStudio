# Exercise the actual v4 export and both readers with the same adopted cells.
$special=New-Interaction 'Hearts'
foreach ($a in $special.Actions) { $a.Enabled=$true }
Set-Scenes $first $special
foreach ($item in $vm.Matrix.Cells) {
    $vm.Matrix.SelectedCell=$item
    $tag="$($item.Action.Id)/$($item.Reaction.Id)"
    $cell=$vm.InteractionText.Current
    $cell.Adoption.Dialogue="$tag/0"
    $cell.Adoption.AdditionalText=@(
        [PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue="$tag/1"},
        [PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue="$tag/2"})
    $cell.BeforeSpeech.Adopted=@("before/$tag")
    $cell.AfterSpeech.Adopted=@("after/$tag/0","after/$tag/1","after/$tag/2")
    $vm.PartnerDialogue.SelectedPartner=$guest
    $vm.PartnerDialogue.Current.Adopted=@("guest/$tag")
}
$start=[PromptMatrixStudio.Services.NormalPlayPackage].GetMethod('StartV2',[Reflection.BindingFlags]'Static,NonPublic')
$cases=@()
foreach ($folder in 'hearts-full','hearts-c','hearts-open','hearts-basic') {
    $full=$folder -eq 'hearts-full'
    $capture=$full -or $folder -eq 'hearts-c'
    $opening=$full -or $folder -eq 'hearts-open'
    foreach ($a in $special.Actions) {
        $a.Enabled=$full -or $a.Id -in $ids -or ($capture -and $a.Id -eq 'capture_heart') -or ($opening -and $a.Id -eq 'open_heart')
    }
    Assert ($export.TryPrepareInteraction($true)) "Export $folder"
    $p=Read-Moved $folder
    $count=if ($full) {48} elseif ($capture -or $opening) {30} else {24}
    Assert ($p.Scenes.Count -eq $count -and $export.InteractionInspection.Contains('特殊素材')) "Scope $folder"
    $base=Join-Path $dir $folder
    foreach ($seed in 0,48,387276917,1077,601) {
        if (!$capture -and $seed -notin 0,48) { continue }
        $employee=$p.Characters | Where-Object Id -eq $first.Id
        $customer=$p.Characters | Where-Object Id -eq $guest.Id
        $employee.FeatureIds.Clear()
        $customer.PreferredFeatureIds.Clear()
        $employee.FeatureIds.Add('test')
        $customer.PreferredFeatureIds.Add('test')
        $g=$start.Invoke($null,@($p.PSObject.BaseObject,[string]$base,[string]$first.Id,[string]$guest.Id,[string]$special.Id,[uint32]$seed,$null,$true))
        Assert ($g.HasCaptureCells -eq $capture -and $g.AvailableActions.Count -eq 4) "Actions $folder"
        $steps=@()
        $order=if (!$seed) {'MMMMM'} else {'IMIMC'}
        foreach ($code in $order.ToCharArray()) {
            $action=@{I='move_intensely';M='match_partner';C='capture_heart'}[[string]$code]
            $turn=$null; $reason=[PromptMatrixGame.Rules.ActionBlockV2]::None; $errorText=''
            $before=$g.State
            if (!$capture -and $code -eq 'C') {
                Assert (!$g.TryPlay($action,4,[ref]$turn,[ref]$reason,[ref]$errorText) -and $reason -eq 'MissingCells' -and $g.State -eq $before) 'C unavailable'
                break
            }
            $damage=$full -and $seed -eq 387276917 -and $code -eq 'C'
            if ($damage) {
                $scene=$p.Scenes | Where-Object { $_.ActionId -eq 'capture_and_open' -and $_.ReactionId -eq 'normal' }
                $image=Join-Path $base $scene.Variants[0].Image
                [IO.File]::WriteAllBytes((Join-Path $base 'images/broken.png'),[byte[]]@(1,2,3))
                $bytes=[IO.File]::ReadAllBytes($image)
                try {
                    [IO.File]::WriteAllBytes($image,[byte[]]@(1,2,3))
                    Assert (!$g.TryPlay($action,4,[ref]$turn,[ref]$reason,[ref]$errorText) -and $reason -eq 'AssetFailure' -and
                        $g.State -eq $before -and $g.History.Count -eq 4) 'WPF broken dedicated image'
                } finally { [IO.File]::WriteAllBytes($image,$bytes) }
            }
            Assert ($g.TryPlay($action,$before.Turns,[ref]$turn,[ref]$reason,[ref]$errorText)) "$folder $seed $code $errorText"
            $expected=$action
            if ($opening -and $turn.SpecialId -eq 'open_heart') { $expected='open_heart' }
            if ($full -and $turn.SpecialCounts -and $turn.SpecialId -eq 'capture_and_open') { $expected='capture_and_open' }
            if ($seed -eq 601 -and $code -eq 'C') {
                Assert ($turn.SpecialId -eq 'capture_and_open' -and !$turn.SpecialCounts -and $turn.ReactionId -eq 'refuse') 'Refusal wins'
            }
            $tag="$expected/$($turn.ReactionId)"
            $visit=@($steps | Where-Object tag -eq $tag).Count
            $asset=$turn.Asset
            Assert ($turn.AssetActionId -eq $expected -and $turn.AssetVisit -eq $visit -and $asset.Dialogue -eq "$tag/$visit" -and
                $asset.Narration -eq "after/$tag/$visit" -and $asset.PreDialogueNarration -eq "before/$tag" -and
                $asset.PartnerDialogue -eq "guest/$tag") "Tracks $folder $seed $tag $visit $($asset.Dialogue)"
            $steps+=@{action=$action;tag=$tag;visit=$visit;candidate=$asset.CandidateId;damage=$damage;
                dialogue=$asset.Dialogue;partner=$asset.PartnerDialogue;before=$asset.PreDialogueNarration;after=$asset.Narration;
                special=$turn.SpecialId;stateSeed=[string]$turn.After.Seed;image=[IO.Path]::GetFileName($asset.ImagePath)}
        }
        $cases+=@{folder=$folder;seed=$seed;employee=$first.Id;customer=$guest.Id;interaction=$special.Id;capture=$capture;steps=$steps}
    }
}
@{cases=$cases} | ConvertTo-Json -Depth 10 | Set-Content (Join-Path $dir 'hearts.json')

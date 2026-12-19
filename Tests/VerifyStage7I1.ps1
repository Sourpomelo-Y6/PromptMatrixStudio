#requires -Version 7.0
# Run in a fresh pwsh -Sta process after building WPF Debug and the Development Player.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=Split-Path $PSScriptRoot -Parent
$root="$repo/TestResults/I1-$([guid]::NewGuid().ToString('N').Substring(0,12))"
New-Item -ItemType Directory $root | Out-Null
Write-Host $root
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path "$repo/PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll"
$exe="$repo/TestResults/UnityBuild/Latest/PromptMatrixGame.exe"
$expected=Import-Csv "$PSScriptRoot/Stage7IFiveTurns.csv"
$seed=387276917
$basic='move_directly','match_partner','move_intensely','feint_stop'
$actions=[ordered]@{
    start='行動開始'; move_directly='素直に動かす'; match_partner='相手に合わせる'
    move_intensely='激しく動かす'; feint_stop='フェイント・急にやめる'
    capture_heart='心をつかむ'; open_heart='心を開く'; capture_and_open='同時発動'
}
$reactions=[ordered]@{normal='通常'; favorable='好意的'; eager='熱心'; refuse='拒否'; confused='戸惑い'; down='ダウン'}
$names=[ordered]@{A='手の動きをまねる'; B='リズムを合わせる'; C='ゆっくり動かす'; D='開始素材のみ'}
$allowed=@{A=$basic; B=$basic; C=@('move_directly','match_partner'); D=@()}
$types=foreach($key in $names.Keys){
    $ids=@('start')+$allowed[$key]
    if($key -in 'A','B'){ $ids+='capture_heart','open_heart','capture_and_open' }
    [ordered]@{
        interaction_type_id=$key; name=$names[$key]
        actions=@(foreach($a in $ids){[ordered]@{id=$a;name=$actions[$a]}})
        reactions=@(foreach($r in $reactions.Keys){[ordered]@{id=$r;name=$reactions[$r]}})
    }
}
$package=[ordered]@{
    schema_version=4;default_language='ja';rule_version=2
    scope=[ordered]@{mode='all';cells=@()}
    features=@([ordered]@{feature_id='tea';name='お茶好き'},[ordered]@{feature_id='music';name='音楽好き'})
    characters=@(
        [ordered]@{character_id='staff';name='花音';character_type='employee';feature_ids=@('tea');preferred_feature_ids=@()}
        [ordered]@{character_id='match';name='佐藤';character_type='customer_or_player';partner_role='customer';feature_ids=@();preferred_feature_ids=@('tea')}
        [ordered]@{character_id='other';name='田中';character_type='customer_or_player';partner_role='customer';feature_ids=@();preferred_feature_ids=@('music')}
    )
    interaction_types=$types;partner_dialogues=@();narrations=@();scenes=@()
}
foreach($type in $types){
    $key=$type.interaction_type_id
    foreach($action in $type.actions){
        $a=$action.id
        foreach($r in $reactions.Keys){
            $cell=[ordered]@{character_id='staff';interaction_type_id=$key;action_id=$a;reaction_id=$r}
            $package.scope.cells+=$cell
            $label="[$key] $($actions[$a])・$($reactions[$r])"
            $variants=foreach($n in 1..3){
                [ordered]@{id="$key-$a-$r-$n";image="images/$key.png";dialogue=[ordered]@{ja="$label 候補$n"}}
            }
            $package.scenes+=($cell+[ordered]@{variants=$variants})
            $package.narrations+=($cell+[ordered]@{position='before';lines=@([ordered]@{ja="$label 描写"})})
            foreach($guest in 'match','other'){
                $package.partner_dialogues+=[ordered]@{character_id=$guest;interaction_type_id=$key;action_id=$a;reaction_id=$r
                    lines=@([ordered]@{ja="$label $guest"})}
            }
        }
    }
}

function New-ComparisonPackage([string]$first){
    $dir="$root/$first/package"
    New-Item -ItemType Directory "$dir/images" | Out-Null
    $sample="$repo/Docs/MaterialComparison"
    foreach($key in 'A','B','C'){Copy-Item "$sample/MossThreeReactions/$key.png" "$dir/images/$key.png"}
    Copy-Item "$sample/NormalPlay/move-intensely-normal.png" "$dir/images/D.png"
    # Existing Unity case A selects the first interaction. Only change presentation order.
    $package.interaction_types=@($types | Where-Object interaction_type_id -eq $first)+
        @($types | Where-Object interaction_type_id -ne $first)
    $package | ConvertTo-Json -Depth 16 | Set-Content "$dir/manifest.json" -Encoding utf8NoBOM
}

function Start-Demo([string]$key,[string]$guest,[uint32]$initialSeed=$seed){
    $demo=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new($initialSeed)
    if(!$demo.TryLoad("$root/A/package/manifest.json")){throw $demo.Message}
    $demo.SelectedCustomer=$demo.Customers | Where-Object Name -eq $guest
    $demo.SelectedInteraction=$demo.Interactions | Where-Object Id -eq $key
    $available=@($demo.AvailableActions | ForEach-Object Id)
    if(($available -join ',') -cne ($allowed[$key] -join ',')){throw "$key actions $available"}
    if($key -eq 'D'){
        if($demo.CanStart -or $demo.TryStart()){throw 'D unexpectedly playable'}
        return
    }
    if(!$demo.TryStart() -or $demo.Rule2State.Stamina -ne 8 -or !$demo.IsRuleV2 -or $demo.Rule2State.Matches -ne ($guest -eq '佐藤')){
        throw "$key $guest $($demo.Message)"
    }
    return $demo
}

function Test-Turn($key,$index,$actual){
    $e=$expected[$index]
    foreach($field in $e.psobject.Properties.Name){
        if([string]$actual[$field] -cne $e.$field){throw "$key turn $($index+1) $field $($actual[$field]) expected $($e.$field)"}
    }
    $id="$key-$($e.asset_action)-$($e.reaction)-$([int]$e.visit+1)"
    if($actual.candidate -cne $id){throw "$key candidate $($actual.candidate) expected $id"}
}

function Get-PixelHash($image){
    $stride=[int][Math]::Ceiling($image.PixelWidth*$image.Format.BitsPerPixel/8)
    $buffer=[byte[]]::new($stride*$image.PixelHeight)
    $image.CopyPixels($buffer,$stride,0)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($buffer))
}

function Test-TurnLimit {
    $case=(Get-Content "$PSScriptRoot/NormalPlayV2Cases.json" -Raw | ConvertFrom-Json).cases |
        Where-Object { $_.seed -eq 1077 -and $_.order -eq 'MMFIM' }
    $demo=Start-Demo A 田中 $case.seed
    $moves=@{M='match_partner'; F='feint_stop'; I='move_intensely'}
    foreach($i in 0..4){
        $id=$moves[[string]$case.order[$i]]
        if(!$demo.TryPlay(($demo.AvailableActions | Where-Object Id -eq $id))){throw $demo.Message}
        $t=$demo.HistoryV2[$i].Turn
        $s=$t.After
        $actual=$t.ReactionId,$s.Stamina,$s.Intimacy,$s.Excitement,$s.Burden,$t.ReactionSeed
        # The reference omits specials. Version 4 also rolls for opening on the last move.
        if($i -eq 4 -and ($null -eq $t.OpenRoll -or $s.Seed -ne 3893007059)){throw 'Final special draw'}
        if($i -lt 4 -and $s.Seed -ne $t.ReactionSeed){throw 'Early special draw'}
        if(($actual -join ',') -cne ($case.steps[$i] -join ',')){throw "MMFIM $i $actual"}
        while($demo.IsShowingResult){if(!$demo.AdvanceResult()){throw 'Read MMFIM'}}
    }
    if(!$demo.IsFinished -or $demo.Rule2State.End -ne 'TurnLimit'){throw 'Expected turn limit'}
    if(!$demo.Rule2Prompt.Contains('満足度 63点　参考料金 600円')){throw $demo.Rule2Prompt}
    $demo.Rule2Prompt | Set-Content "$root/turn-limit.txt"
}

function Test-WpfRoute($key){
    $demo=Start-Demo $key 佐藤
    $image=[Windows.Media.Imaging.BitmapImage]::new([uri]"$root/A/package/images/$key.png")
    $pixels=Get-PixelHash $image
    foreach($i in 0..4){
        $id=$expected[$i].action
        $move=if($id -eq 'capture_heart'){$demo.CaptureAction}else{$demo.AvailableActions | Where-Object Id -eq $id}
        if(!$demo.TryPlay($move)){throw $demo.Message}
        $t=$demo.HistoryV2[$i].Turn
        $s=$t.After
        $row=[ordered]@{action=$t.ActionId;reaction=$t.ReactionId;asset_action=$t.AssetActionId;visit=$t.AssetVisit
            roll=$t.Roll;open_roll=($t.OpenRoll ?? -1);seed=$s.Seed;stamina=$s.Stamina;intimacy=$s.Intimacy
            excitement=$s.Excitement;burden=$s.Burden;end=[int]$s.End;candidate=$t.Asset.CandidateId}
        Test-Turn $key $i $row
        if(!$t.Asset.Dialogue.StartsWith("[$key]") -or !$t.Asset.Dialogue.EndsWith("候補$($t.AssetVisit+1)")){throw $t.Asset.Dialogue}
        if((Get-PixelHash $demo.ResultImage) -cne $pixels){throw "$key wrong image"}
        $row.image_sha256=$pixels
        [pscustomobject]$row
        while($demo.IsShowingResult){if(!$demo.AdvanceResult()){throw 'Read'}}
    }
    if(!$demo.IsFinished -or !$demo.Rule2Prompt.Contains('満足度 96点　参考料金 700円')){throw $demo.Rule2Prompt}
}

function Test-PlayerRoute($key){
    $dir="$root/$key"
    $report="$dir/h2-A.json"
    $log="$dir/player.log"
    $p=Start-Process -WindowStyle Hidden -PassThru -FilePath $exe -ArgumentList @(
        '-screen-fullscreen','0','-screen-width',1600,'-screen-height',900,
        '--service-save-stage','g6-h2-A','--service-save-root',('"'+$dir+'"'),
        '--service-save-report',('"'+$report+'"'),'-logFile',('"'+$log+'"'))
    if(!$p.WaitForExit(90000)){Stop-Process -Id $p.Id;throw "Timeout $key"}
    if($p.ExitCode -ne 0 -or !(Get-Content $report -Raw|ConvertFrom-Json).allPassed){throw "See $log"}
    $hash=(Get-FileHash "$dir/package/manifest.json").Hash.ToLowerInvariant()
    $file=Get-Content "$dir/$hash.json" -Raw | ConvertFrom-Json -AsHashtable
    $bill=$file.receipts[0]
    if($file.format_version -ne 3 -or $file.generation -ne 12 -or $file.active.Count -or $file.receipts.Count -ne 1 -or
        $bill.interaction_id -cne $key -or $bill.initial_seed -ne $seed -or $bill.turns.Count -ne 5 -or
        $bill.satisfaction -ne 96 -or $bill.fee -ne 700){throw "Ledger $key"}
    foreach($i in 0..4){Test-Turn $key $i $bill.turns[$i]}
    [pscustomobject]@{interaction=$key;manifest=$hash;score=$bill.satisfaction;fee=$bill.fee;generation=$file.generation}
}

foreach($key in 'A','B'){New-ComparisonPackage $key}
foreach($guest in '佐藤','田中'){
    foreach($key in $names.Keys){$null=Start-Demo $key $guest}
}
foreach($key in 'A','B'){Test-WpfRoute $key | Export-Csv "$root/$key/wpf.csv"}
Test-TurnLimit
if((Import-Csv "$root/A/wpf.csv")[0].image_sha256 -eq (Import-Csv "$root/B/wpf.csv")[0].image_sha256){throw 'Identical A/B images'}
Write-Host 'WPF passed: A/B/C/D, both affinities, two five-turn routes'
$rows=foreach($key in 'A','B'){Test-PlayerRoute $key}
$rows | Export-Csv "$root/results.csv"
$rows

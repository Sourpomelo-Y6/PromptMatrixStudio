#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^19HBuild-[a-f0-9]{32}$')][string]$Build,[ValidatePattern('^8D-[0-9a-f]{32}$')][string]$Fixture='8D-8308db6284b84ab48cc5500367fa406b',
    [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string[]]$Sizes=@('1024x768','1280x720','1400x900','1600x900','1920x1080'))
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe="$results/$Build/Player/Probe.exe"
$root=New-Item -ItemType Directory "$results/19H-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $root.FullName
Copy-Item -LiteralPath "$results/$Fixture/multi" -Destination "$root/package" -Recurse
$manifest="$root/package/manifest.json"
$data=Get-Content $manifest -Raw | ConvertFrom-Json
$data.characters | Where-Object character_type -eq customer_or_player | ForEach-Object { $_.preferred_feature_ids=@('tea') }
$extra=(Get-Content "$results/$Fixture/4/manifest.json" -Raw).Replace('"staff"','"staff5"') | ConvertFrom-Json
$data.characters+=@($extra.characters | Where-Object character_type -eq employee)
$data.scope.cells+=$extra.scope.cells
$data.scenes+=$extra.scenes
$data.narrations+=$extra.narrations
$data.switch_outs+=$extra.switch_outs
$names=@('花音・ロングネーム試験','凛','葵','美咲','遥')
$i=0
foreach($staff in $data.characters | Where-Object character_type -eq employee){$staff.name=$names[$i++]}
# The first and fifth mock employees share image A.
foreach($scene in $data.scenes){
    if($scene.interaction_type_id -ne 'A'){continue}
    $pic=switch($scene.character_id){'staff2'{'B'} 'staff3'{'C'} 'staff4'{'D'} default{'A'}}
    foreach($v in $scene.variants){$v.image="images/$pic.png"}
}
$data.features+=@([pscustomobject]@{feature_id='book';name='読書好き'})
$traits='tea,music','music,book','book,tea','tea','music'
$i=0
foreach($person in $data.characters | Where-Object character_type -eq employee){$person.feature_ids=@($traits[$i++].Split(','))}
foreach($id in 'third','fourth'){
    $copy=$data.characters[1] | ConvertTo-Json -Depth 8 | ConvertFrom-Json
    $copy.character_id=$id
    $data.characters+=@($copy)
    foreach($line in @($data.partner_dialogues | Where-Object character_id -eq match)){
        $clone=$line | ConvertTo-Json -Depth 12 | ConvertFrom-Json
        $clone.character_id=$id
        $data.partner_dialogues+=@($clone)
    }
}
$likes='tea,music','music,book','book,tea','music,tea'
$customers='佐藤','田中','鈴木','伊藤'
$i=0
foreach($person in $data.characters | Where-Object character_type -eq customer_or_player){
    $person.name=$customers[$i]
    $person.preferred_feature_ids=@($likes[$i++].Split(','))
}
$data.schema_version=5
$data | Add-Member personality_version 1
$i=0
foreach($staff in $data.characters | Where-Object character_type -eq employee){
    $staff | Add-Member personality_id @('friendly','bright','diligent','quiet','cool')[$i]
    $staff | Add-Member reaction_style_id @('early','early','early','late','standard')[$i]
    $staff | Add-Member skill_id @('welcome','start','backup','backup','comfort')[$i]
    $i++
}
$data | ConvertTo-Json -Depth 32 | Set-Content $manifest -Encoding utf8NoBOM
Add-Type -AssemblyName System.Drawing
$captions=[ordered]@{
    '01-profile'='担当詳細と育成';'02-condition'='傾向と発動条件';'03-live'='接客中の発動'
    '04-limit'='移動量の上限';'05-backup'='代理での発動';'06-plain'='発動なし'
    '07-history'='精算済みの履歴';'08-report'='担当別の集計';'09-stars'='相性別の反応'
    '10-previous'='再起動後の前期表示';'11-restored'='再開後の詳細'
}
foreach($size in $Sizes){
    $run=New-Item -ItemType Directory "$root/$size"
    $width,$height=$size.Split('x')
    foreach($stage in 'h19-start','h19-resume'){
        $log="$run/$stage.log"
        $p=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
            '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
            '--manifest',('"'+$root+'/package/manifest.json"'),'--service-save-root',('"'+$run+'"'),
            '--service-save-stage',$stage,'-logFile',('"'+$log+'"'))
        if(!$p.WaitForExit(300000)){Stop-Process -Id $p.Id;throw "Timed out: $log"}
        if($p.ExitCode -or !(Test-Path "$run/$stage.txt") -or (Select-String -Path $log -Pattern 'Exception:|Assertion failed')){
            Select-String -Path $log -Pattern 'Exception:|Assertion failed' | Select-Object -Last 5
            throw "See $log"
        }
        $report=Get-Content "$run/$stage.txt" -Raw
        if(!$report.StartsWith($size)){throw $report}
        Write-Host "$stage $report"
    }
    $shots=@($captions.Keys)
    if([int]$size.Split('x')[0] -lt 1400){$shots+='08-requests'}
    foreach($name in $shots){
        $img=[Drawing.Image]::FromFile("$run/$name.png")
        try { if($img.Width -ne $width -or $img.Height -ne $height){throw "$size $name"} }
        finally { $img.Dispose() }
    }
}

$nav=($Sizes | ForEach-Object {"<a href='#$_'>$_</a>"}) -join ' '
$sections=foreach($size in $Sizes){
    "<section id='$size'><h2>$size</h2><div>"
    $shots=@($captions.Keys)
    if([int]$size.Split('x')[0] -lt 1400){$shots+='08-requests'}
    foreach($name in $shots){
        $path="$size/$name.png"
        "<a href='$path'><img loading='lazy' src='$path' alt='$(if($name -eq '08-requests'){'指名と代理担当'}else{$captions[$name]})'><strong>$(if($name -eq '08-requests'){'指名と代理担当'}else{$captions[$name]})</strong></a>"
    }
    '</div></section>'
}
@"
<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>第19-H　キャラクターの個性｜Debug Player</title>
<style>body{background:#fcf6e6;color:#103c34;font:16px system-ui;margin:0 auto;padding:2vw;max-width:1400px}nav{position:sticky;top:0;background:#103c34;padding:16px;display:flex;gap:20px;flex-wrap:wrap}a{color:inherit;text-decoration:none}nav a{color:#fff3c9}section{scroll-margin-top:100px}div{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,440px),1fr));gap:20px}img{width:100%;display:block;margin-bottom:8px}h2{border-bottom:2px solid #d4ac59;padding:12px 0}strong{display:block;margin-bottom:12px}</style>
<h1>第19-H　キャラクターの個性</h1><p>Unity Development Player の実画面。画像を選ぶと原寸で開きます。模擬素材で撮影。14日間営業し、再起動後の前期分析を確認。</p>
<nav>$nav</nav>
$($sections -join [Environment]::NewLine)
</html>
"@ | Set-Content "$root/index.html" -Encoding utf8NoBOM

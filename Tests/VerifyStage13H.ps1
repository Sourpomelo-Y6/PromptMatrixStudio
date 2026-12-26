#requires -Version 7
param([ValidatePattern('^8D-[0-9a-f]{32}$')][string]$Fixture='8D-8308db6284b84ab48cc5500367fa406b',
    [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string[]]$Sizes=@('1024x768','1280x720','1400x900','1600x900','1920x1080'))
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe="$results/UnityBuild/Latest/PromptMatrixGame.exe"
$root=New-Item -ItemType Directory "$results/13H-$([guid]::NewGuid().ToString('N').Substring(0,12))"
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
$names=@('花音','凛','葵','美咲','遥')
$i=0
foreach($staff in $data.characters | Where-Object character_type -eq employee){$staff.name=$names[$i++]}
# The first and fifth mock employees share image A.
foreach($scene in $data.scenes){
    if($scene.interaction_type_id -ne 'A'){continue}
    $pic=switch($scene.character_id){'staff2'{'B'} 'staff3'{'C'} 'staff4'{'D'} default{'A'}}
    foreach($v in $scene.variants){$v.image="images/$pic.png"}
}
$data | ConvertTo-Json -Depth 32 | Set-Content $manifest -Encoding utf8NoBOM
Add-Type -AssemblyName System.Drawing
$captions=[ordered]@{'01-opening'='開店準備';'02-locked'='待合拡張前の条件';'03-waiting'='待合の購入案';'04-short'='資金不足';'05-seat'='5席目の見積もり';'06-draft'='再起動後の購入案';'07-costs'='開店前の費用確認';'08-shop'='5席の店内';'09-resumed'='営業途中から再開';'09b-forecast'='繁忙日の5人編成';'10-comfort'='待機猶予の延長';'11-rest'='休憩室の追加';'12-summary'='閉店収支';'13-invest'='5席目の期間比較';'13b-details'='投資判断の詳細';'14-usage'='快適設備の利用';'15-filter'='30日・営業日型別';'16-owned'='所有設備と累計支出';'17-manual'='手動で5席目へ案内'}
foreach($size in $Sizes){
    $run=New-Item -ItemType Directory "$root/$size"
    $width,$height=$size.Split('x')
    foreach($stage in 'h13-start','h13-draft','h13-resume'){
        $log="$run/$stage.log"
        $p=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
            '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
            '--manifest',('"'+$root+'/package/manifest.json"'),'--service-save-root',('"'+$run+'"'),
            '--service-save-stage',$stage,'-logFile',('"'+$log+'"'))
        if(!$p.WaitForExit(120000)){Stop-Process -Id $p.Id;throw "Timed out: $log"}
        if($p.ExitCode -or !(Test-Path "$run/$stage.txt") -or (Select-String -Path $log -Pattern 'Exception:|Assertion failed')){
            Select-String -Path $log -Pattern 'Exception:|Assertion failed' | Select-Object -Last 5
            throw "See $log"
        }
        $report=Get-Content "$run/$stage.txt" -Raw
        if(!$report.StartsWith($size)){throw $report}
        Write-Host "$stage $report"
    }
    if((Get-FileHash "$run/08-shop.png").Hash -ne (Get-FileHash "$run/09-resumed.png").Hash){
        throw "Shop changed after restart: $size"
    }
    foreach($name in $captions.Keys){
        $img=[Drawing.Image]::FromFile("$run/$name.png")
        try { if($img.Width -ne $width -or $img.Height -ne $height){throw "$size $name"} }
        finally { $img.Dispose() }
    }
}

$nav=($Sizes | ForEach-Object {"<a href='#$_'>$_</a>"}) -join ' '
$sections=foreach($size in $Sizes){
    "<section id='$size'><h2>$size</h2><div>"
    foreach($name in $captions.Keys){
        $path="$size/$name.png"
        "<a href='$path'><img loading='lazy' src='$path' alt='$($captions[$name])'><strong>$($captions[$name])</strong></a>"
    }
    '</div></section>'
}
@"
<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>第13-H　店舗管理と設備投資｜Debug Player</title>
<style>body{background:#fcf6e6;color:#103c34;font:16px system-ui;margin:0 auto;padding:2vw;max-width:1400px}nav{position:sticky;top:0;background:#103c34;padding:16px;display:flex;gap:20px;flex-wrap:wrap}a{color:inherit;text-decoration:none}nav a{color:#fff3c9}section{scroll-margin-top:100px}div{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,440px),1fr));gap:20px}img{width:100%;display:block;margin-bottom:8px}h2{border-bottom:2px solid #d4ac59;padding:12px 0}strong{display:block;margin-bottom:12px}</style>
<h1>第13-H　店舗管理と設備投資</h1><p>Unity Development Player の実画面。画像を選ぶと原寸で開きます。模擬素材で撮影。購入案と5席営業を別プロセスで再開。14日分の経営から設備利用と支出を確認。</p>
<nav>$nav</nav>
$($sections -join [Environment]::NewLine)
</html>
"@ | Set-Content "$root/index.html" -Encoding utf8NoBOM

#requires -Version 7
param([ValidatePattern('^8D-[0-9a-f]{32}$')][string]$Fixture='8D-8308db6284b84ab48cc5500367fa406b',
    [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string[]]$Sizes=@('1024x768','1280x720','1400x900','1600x900','1920x1080'))
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe="$results/UnityBuild/Latest/PromptMatrixGame.exe"
$root=New-Item -ItemType Directory "$results/11G-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $root.FullName
Copy-Item -LiteralPath "$results/$Fixture/multi" -Destination "$root/package" -Recurse
$manifest="$root/package/manifest.json"
$data=Get-Content $manifest -Raw | ConvertFrom-Json
$data.characters | Where-Object character_type -eq customer_or_player | ForEach-Object { $_.preferred_feature_ids=@('tea') }
$names=@('花音','凛','葵','美咲')
$i=0
foreach($staff in $data.characters | Where-Object character_type -eq employee){$staff.name=$names[$i++]}
# Give the four mock employees distinct example art using the package's existing test images.
foreach($scene in $data.scenes){
    if($scene.interaction_type_id -ne 'A'){continue}
    $pic=switch($scene.character_id){'staff2'{'B'} 'staff3'{'C'} 'staff4'{'D'} default{'A'}}
    foreach($v in $scene.variants){$v.image="images/$pic.png"}
}
$data | ConvertTo-Json -Depth 32 | Set-Content $manifest -Encoding utf8NoBOM
Add-Type -AssemblyName System.Drawing
foreach($size in $Sizes){
    $run=New-Item -ItemType Directory "$root/$size"
    $width,$height=$size.Split('x')
    foreach($stage in 'g11-start','g11-resume'){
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
    foreach($name in '01-opening','01b-busy','01c-result','02-forecast','03-summary','04-store','05-staff','06-guests','07-month','08-busy','09-days','10-receipts'){
        $img=[Drawing.Image]::FromFile("$run/$name.png")
        try { if($img.Width -ne $width -or $img.Height -ne $height){throw "$size $name"} }
        finally { $img.Dispose() }
    }
}
$captions=[ordered]@{'01-opening'='初日の開店準備';'01b-busy'='14日目の繁忙予測';'01c-result'='待ち切れの発生';'02-forecast'='再開後の来店予測';'03-summary'='閉店時の予測と実績';'04-store'='直近7日と前期間';'05-staff'='担当別の実績';'06-guests'='客別の実績';'07-month'='直近30日・確定15日';'08-busy'='繁忙日の収支';'09-days'='繁忙日の一覧';'10-receipts'='繁忙日の10件の伝票'}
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
<title>第11-G　来店予測と経営分析｜Debug Player</title>
<style>body{background:#fcf6e6;color:#103c34;font:16px system-ui;margin:0 auto;padding:2vw;max-width:1400px}nav{position:sticky;top:0;background:#103c34;padding:16px;display:flex;gap:20px;flex-wrap:wrap}a{color:inherit;text-decoration:none}nav a{color:#fff3c9}section{scroll-margin-top:100px}div{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,440px),1fr));gap:20px}img{width:100%;display:block;margin-bottom:8px}h2{border-bottom:2px solid #d4ac59;padding:12px 0}strong{display:block;margin-bottom:12px}</style>
<h1>第11-G　来店予測と経営分析</h1><p>Unity Development Player の実画面。画像を選ぶと原寸で開きます。15日目に再起動し、予測と実績、担当別・客別の集計、繁忙日の伝票を確認。</p>
<nav>$nav</nav>
$($sections -join [Environment]::NewLine)
</html>
"@ | Set-Content "$root/index.html" -Encoding utf8NoBOM

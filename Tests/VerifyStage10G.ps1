#requires -Version 7
param([ValidatePattern('^8D-[0-9a-f]{32}$')][string]$Fixture='8D-8308db6284b84ab48cc5500367fa406b',
    [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string[]]$Sizes=@('1024x768','1280x720','1400x900','1600x900','1920x1080'))
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe="$results/UnityBuild/Latest/PromptMatrixGame.exe"
$root=New-Item -ItemType Directory "$results/10G-$([guid]::NewGuid().ToString('N').Substring(0,12))"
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
    foreach($stage in 'g10-start','g10-resume'){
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
    foreach($name in '01-initial','02-result-1','02-result-2','02-result-3','02-result-4','03-morning','04-skill','05-assign','06-override','07-summary','08-growth','09-receipts','10-history'){
        $img=[Drawing.Image]::FromFile("$run/$name.png")
        try { if($img.Width -ne $width -or $img.Height -ne $height){throw "$size $name"} }
        finally { $img.Dispose() }
    }
}
$captions=[ordered]@{'01-initial'='初日の準備';'02-result-1'='1日目';'02-result-2'='2日目';'02-result-3'='3日目';'02-result-4'='4日目';'03-morning'='5日目の準備';'04-skill'='交流別習熟';'05-assign'='希望担当';'06-override'='手動変更';'07-summary'='閉店収支';'08-growth'='成長と常連';'09-receipts'='来店別伝票';'10-history'='1日目の履歴'}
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
<title>第10-G　成長と常連｜Debug Player</title>
<style>body{background:#fcf6e6;color:#103c34;font:16px system-ui;margin:0 auto;padding:2vw;max-width:1400px}nav{position:sticky;top:0;background:#103c34;padding:16px;display:flex;gap:20px;flex-wrap:wrap}a{color:inherit;text-decoration:none}nav a{color:#fff3c9}section{scroll-margin-top:100px}div{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,440px),1fr));gap:20px}img{width:100%;display:block;margin-bottom:8px}h2{border-bottom:2px solid #d4ac59;padding:12px 0}strong{display:block;margin-bottom:12px}</style>
<h1>第10-G　成長と常連</h1><p>Unity Development Player の実画面。画像を選ぶと原寸で開きます。5日目に再起動し、希望担当の変更と過去日の履歴を確認。</p>
<nav>$nav</nav>
$($sections -join [Environment]::NewLine)
</html>
"@ | Set-Content "$root/index.html" -Encoding utf8NoBOM

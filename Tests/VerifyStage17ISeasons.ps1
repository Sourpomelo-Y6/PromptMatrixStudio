#requires -Version 7
param([ValidatePattern('^17IBuild-[a-f0-9]{12}$')][string]$Build,[ValidatePattern('^17H-[0-9a-f]{12}$')][string]$Fixture='17H-69ebebba3ffe',
    [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string[]]$Sizes=@('1280x720'))
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$exe=if($Build){"$results/$Build/TestResults/UnityBuild/Latest/PromptMatrixGame.exe"}else{"$results/UnityBuild/Latest/PromptMatrixGame.exe"}
$root=New-Item -ItemType Directory "$results/17I-ui-$([guid]::NewGuid().ToString('N').Substring(0,12))"
Write-Host $root.FullName
Copy-Item -LiteralPath "$results/$Fixture/package" -Destination "$root/package" -Recurse
Add-Type -AssemblyName System.Drawing
$captions=[ordered]@{'legacy9'='形式9の再開';'legacy9-analysis'='形式9の分析';'Spring'='春';'Summer'='夏';'Autumn'='秋';'Winter'='冬';'winter30'='冬の30日';'autumn30'='前期の秋'}
foreach($size in $Sizes){
    $run=New-Item -ItemType Directory "$root/$size"
    $width,$height=$size.Split('x')
    foreach($stage in 'h17-legacy','h17-seasons'){
        $log="$run/$stage.log"
        $p=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
            '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
            '--manifest',('"'+$root+'/package/manifest.json"'),'--service-save-root',('"'+$run+'"'),
            '--service-save-stage',$stage,'-logFile',('"'+$log+'"'))
        if(!$p.WaitForExit(600000)){Stop-Process -Id $p.Id;throw "Timed out: $log"}
        if($p.ExitCode -or !(Test-Path "$run/$stage.txt") -or (Select-String -Path $log -Pattern 'Exception:|Assertion failed')){
            Select-String -Path $log -Pattern 'Exception:|Assertion failed' | Select-Object -Last 5
            throw "See $log"
        }
        $report=Get-Content "$run/$stage.txt" -Raw
        if(!$report.StartsWith($size)){throw $report}
        Write-Host "$stage $report"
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
<title>第17-I　四季と旧形式の再開｜Debug Player</title>
<style>body{background:#fcf6e6;color:#103c34;font:16px system-ui;margin:0 auto;padding:2vw;max-width:1400px}nav{position:sticky;top:0;background:#103c34;padding:16px;display:flex;gap:20px;flex-wrap:wrap}a{color:inherit;text-decoration:none}nav a{color:#fff3c9}section{scroll-margin-top:100px}div{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,440px),1fr));gap:20px}img{width:100%;display:block;margin-bottom:8px}h2{border-bottom:2px solid #d4ac59;padding:12px 0}strong{display:block;margin-bottom:12px}</style>
<h1>第17-I　四季と旧形式の再開</h1><p>Unity Development Player の実画面。画像を選ぶと原寸で開きます。模擬素材で撮影。形式9の再開と形式10の120営業日を確認。</p>
<nav>$nav</nav>
$($sections -join [Environment]::NewLine)
</html>
"@ | Set-Content "$root/index.html" -Encoding utf8NoBOM

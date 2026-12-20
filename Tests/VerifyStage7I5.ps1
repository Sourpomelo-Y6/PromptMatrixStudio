#requires -Version 7
param([string]$Fixture='I44-e7e50d919b75',
    [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string]$Size='1280x720')
$width,$height=$Size.Split('x')
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if($Fixture -notmatch '^I44-[a-f0-9]{12}$'){throw 'Invalid WPF fixture'}
$repo=Split-Path $PSScriptRoot -Parent
$inputRoot="$repo/TestResults/$Fixture"
$root="$repo/TestResults/I5-$([guid]::NewGuid().ToString('N').Substring(0,12))"
$exe="$repo/TestResults/UnityBuild/Latest/PromptMatrixGame.exe"
New-Item -ItemType Directory "$root/package/images"|Out-Null
Write-Host $root
Copy-Item "$inputRoot/manifest.json" "$root/package"
foreach($name in 'A','B','C','D','exit'){Copy-Item "$inputRoot/images/$name.png" "$root/package/images"}
New-Item -ItemType Directory "$root/optional/images"|Out-Null
Copy-Item "$root/package/images/*.png" "$root/optional/images"
$optional=Get-Content "$root/package/manifest.json" -Raw|ConvertFrom-Json
$optional.switch_outs[0].PSObject.Properties.Remove('narration')
$optional|ConvertTo-Json -Depth 20|Set-Content "$root/optional/manifest.json"
$total=0
foreach($stage in 'solo','before','exit','start','read','finish','pay','paid'){
    $log="$root/$stage.log"
    $report="$root/$stage.json"
    $player=Start-Process -WindowStyle Hidden -PassThru -FilePath $exe -ArgumentList @(
        '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
        '--service-save-stage',"i5-$stage",'--service-save-root',('"'+$root+'"'),
        '--service-save-report',('"'+$report+'"'),'-logFile',('"'+$log+'"'))
    if(!$player.WaitForExit(90000)){Stop-Process -Id $player.Id;throw "Timeout $stage"}
    if($player.ExitCode -ne 0 -or !(Test-Path $report)){
        Select-String 'Exception|Error|Failed' $log | Select-Object -Last 6
        throw "See $log"
    }
    $result=Get-Content $report -Raw|ConvertFrom-Json
    if(!$result.allPassed){throw $report}
    $total+=$result.checks.Count
    Write-Host "$stage $($result.checks.Count)"
    if($stage -eq 'solo'){
        $expected=Get-Content "$inputRoot/play.txt" -First 6|ForEach-Object {$_ -replace '^\d+ ',''}
        if(($expected -join '|') -cne ((Get-Content "$root/turns.txt") -join '|')){throw 'WPF mismatch'}
        if(Test-Path "$root/format4"){throw 'Solo wrote a save'}
    }
}
$pages=[ordered]@{
    '01-actions'='単独交流の行動選択'; '02-text'='画像なしの切り替え'; '03-score'='10手終了'; '03-tail'='履歴末尾'
    '04-choice'='切り替え先の選択'; '05-retry'='保存失敗と再試行'; '06-exit'='区切り'
    '07-resume'='再起動時の未読案内'; '08-start'='開始'; '08-floor'='未読のまま店内へ'
    '09-history'='1手の履歴に2場面'; '10-confirm'='終了の確認'; '11-pending'='精算待ち'; '12-paid'='精算完了'
}
$html='<meta charset="utf-8"><title>第7-I-5 Unity</title><style>body{max-width:1280px;margin:2em auto;background:#fcf8ef;color:#103e36;font:16px sans-serif}img{width:100%}a{display:inline-block;color:inherit;padding:.5em}</style><h1>第7-I-5　Unity Development Player</h1><p>'+$Size+'　単独交流・1席営業・再起動</p>'
foreach($id in $pages.Keys){$html+="<a href='#$id'>$($pages[$id])</a>"}
foreach($id in $pages.Keys){
    if(!(Test-Path "$root/$id.png")){throw "Missing $id"}
    $html+="<h2 id='$id'>$($pages[$id])</h2><a href='$id.png'><img loading='lazy' src='$id.png'></a>"
}
$html|Set-Content "$root/index.html" -Encoding utf8
"Passed $total checks. WPF candidate IDs and seeds match."

#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^I6-[a-zA-Z0-9-]+$')][string]$Run,
      [switch]$NewOnly)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$dir="$results/$Run"
function Get-RunId($label,$prefix){
    $log=Get-Content "$dir/$label.log" -Raw
    if($log -notmatch "$prefix-([a-f0-9]{32}|[a-f0-9]{12})\b"){throw "Missing $prefix ID in $label"}
    $Matches[1]
}
function Test-Frame($path,$size){
    $image=[Drawing.Bitmap]::new($path)
    try{
        if("$($image.Width)x$($image.Height)" -ne $size){throw "Size mismatch $path"}
        $colors=[Collections.Generic.HashSet[int]]::new()
        for($x=10;$x -lt $image.Width;$x+=30){
            for($y=10;$y -lt $image.Height;$y+=30){[void]$colors.Add($image.GetPixel($x,$y).ToArgb())}
        }
        if($colors.Count -lt 12){throw "Blank $path"}
    }finally{$image.Dispose()}
}
$wpf=Get-RunId I44 I44
$source="$results/I44-$wpf"
$checks=Get-Content "$source/checks.txt"
if($checks.Count -ne 813 -or @($checks -like 'Manifest *').Count -ne 3){throw 'WPF totals'}
$pages=[ordered]@{
    '01-actions'='行動選択';'04-choice'='切り替え先';'05-retry'='保存の再試行'
    '06-exit'='区切り';'07-resume'='再起動';'08-start'='次の開始';'08-floor'='未読で店内へ'
    '09-history'='切り替え履歴';'02-text'='開始素材なし';'03-tail'='履歴末尾'
    '03-score'='10手終了';'10-confirm'='終了確認';'11-pending'='精算待ち';'12-paid'='精算完了'
}
$views=[ordered]@{
    actions='行動選択';choices='切り替え先';retry='素材の再試行';exit='区切り';start='次の開始';last='両方なし'
    single='開始のみ';text='区切りと案内';tail='履歴末尾';score='10手終了';confirm='終了確認';history='切り替え履歴'
}
$sizes='1024x768','1280x720','1400x900','1600x900','1920x1080'
$html=[Text.StringBuilder]::new()
[void]$html.Append('<!doctype html><meta charset="utf-8"><title>第7-I-6 交流試遊</title><style>body{font:16px system-ui;color:#143c32;background:#faf7ed;margin:3%}nav{position:sticky;top:0;padding:1em;background:#103d33}a{color:inherit}nav a{color:white;margin-right:2em}section{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(450px,100%),1fr));gap:18px}figure{margin:0}img{width:100%;display:block}h2{scroll-margin-top:4em}</style><h1>第7-I-6　交流試遊</h1><p>実Debug PlayerとWPF実タブの記録。画像を選ぶと原寸で開きます。</p><nav>')
foreach($size in $sizes){[void]$html.Append("<a href='#s$size'>$size</a>")}
[void]$html.Append('</nav>')
$expected=[ordered]@{fixed='TurnLimit|77|600';multiple='TurnLimit|69|600';return='Manual|39|80'}
$rows=foreach($size in $sizes){
    $width=$size.Split('x')[0]
    $id=Get-RunId "I5-$size" I5
    $player="$results/I5-$id"
    if((Get-FileHash "$player/package/manifest.json").Hash -ne (Get-FileHash "$source/manifest.json").Hash){throw "Manifest $size"}
    foreach($route in $expected.Keys){
        $a=Get-Content "$source/$width-$route.txt"
        $b=Get-Content "$player/$route.txt"
        $count=if($route -eq 'return'){5}else{11}
        if($a.Count -ne $count -or $a[-1] -cne $expected[$route] -or ($a -join ';') -cne ($b -join ';') -or
            ($a -join ';') -cne ((Get-Content "$source/1024-$route.txt") -join ';')){throw "Trace $size $route"}
    }
    $n=0
    foreach($stage in 'solo','before','exit','start','read','finish','pay','paid'){
        $report=Get-Content "$player/$stage.json" -Raw|ConvertFrom-Json
        if(!$report.allPassed -or (Select-String 'Exception:|Error:' "$player/$stage.log")){throw "Player $size $stage"}
        $n+=$report.checks.Count
    }
    if($n -ne 234 -or @($checks -like "$width *").Count -ne 162){throw "Checks $size"}
    $sha=(Get-FileHash "$player/package/manifest.json").Hash.ToLowerInvariant()
    $save=Get-Content "$player/format4/$sha.json" -Raw|ConvertFrom-Json
    if($save.format_version -ne 4 -or $save.generation -ne 11 -or $save.active.Count -or $save.receipts.Count -ne 1 -or
        $save.receipts[0].fee -ne 80 -or $save.receipts[0].satisfaction -ne 39){throw "Settlement $size"}
    [void]$html.Append("<h2 id='s$size'>$size　単独10手 69点・600円 ／ 営業4手 39点・80円</h2>")
    foreach($platform in 'Unity','WPF'){
        [void]$html.Append("<h3>$platform</h3><section>")
        $items=if($platform -eq 'Unity'){$pages}else{$views}
        foreach($page in $items.Keys){
            $path=if($platform -eq 'Unity'){"I5-$id/$page.png"}else{"I44-$wpf/$width-$page.png"}
            Test-Frame "$results/$path" $size
            [void]$html.Append("<figure><a href='../$path'><img loading='lazy' src='../$path'></a><figcaption>$($items[$page])</figcaption></figure>")
        }
        [void]$html.Append('</section>')
    }
    $row=[ordered]@{Size=$size;I44=$wpf;I5=$id;WPF=162;Player=$n;Turns=24;Pictures=26}
    if(!$NewOnly){
        foreach($label in 'H2','G6','UnityRule2'){$row[$label]=Get-RunId "$label-$size" $label}
        if(!(Select-String '^E 12 12/0/1/96/700' "$dir/H2-$size.log") -or
            !(Select-String '^Passed 81 checks' "$dir/G6-$size.log")){throw "Legacy checks $size"}
    }
    [pscustomobject]$row
}
$rows|Export-Csv "$dir/results.csv"
$html.ToString()|Set-Content "$dir/index.html" -Encoding utf8
$rows|Format-Table Size,I5,WPF,Player,Turns,Pictures
if(!$NewOnly){
    $w=Get-RunId WpfRule2 WpfRule2
    & "$PSScriptRoot/VerifyStage7HResults.ps1" -PlayIds $rows.H2 -BeforeId f459ba61a48c -WpfId $w
    & "$PSScriptRoot/VerifyStage7GResults.ps1" -VisitIds $rows.UnityRule2 -ServiceIds $rows.G6 -WpfId $w -FloorId (Get-RunId floor Floor) -ExchangeId (Get-RunId exchange Floor)
}

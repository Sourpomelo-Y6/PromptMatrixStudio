# Run after VerifyUnityGame.ps1 with the ID of its TestResults/UnityVerification-* folder.
param([Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{32}$')][string]$RunId)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$base = Join-Path $repo "TestResults/UnityVerification-$RunId"
$exe = Join-Path $repo 'TestResults/UnityBuild/Latest/PromptMatrixGame.exe'
# Leave room for the save hash and atomic write suffix on Windows.
$root = Join-Path $repo ('TestResults/Floor-' + [guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -ItemType Directory $root | Out-Null
Write-Host $root
$source = Join-Path $base 'normal/independent/all'
$demo = Join-Path $root 'demo'
Copy-Item -LiteralPath $source -Destination $demo -Recurse

# Keep the original unsupported action for the disabled button case. Adapt only the duplicate.
$manifest = Join-Path $demo 'manifest.json'
$data = Get-Content $manifest -Raw | ConvertFrom-Json
$staff = @($data.characters | Where-Object character_type -eq 'employee')
$guests = @($data.characters | Where-Object partner_role -eq 'customer')
if ($staff.Count -ne 2 -or $guests.Count -ne 2 -or $data.interaction_types.Count -ne 2) { throw 'Unexpected fixture' }
$id = [guid]::NewGuid().ToString('N')
$data.features = @(@{feature_id=$id;name='落ち着いた口調'})
$staff[0].feature_ids = @($id)
$guests[0].preferred_feature_ids = @($id)
$staff[0].name = '花音'
$staff[1].name = '美咲'
$guests[0].name = '佐藤'
$guests[1].name = '田中'
$data.interaction_types[0].name = '手の動きをまねる'
$data.interaction_types[1].name = 'コーヒーを楽しむ'
foreach ($type in $data.interaction_types) {
    $type.actions[0].id = 'match_partner'
    $type.actions[0].name = '相手に合わせる'
}
foreach ($row in ($data.scope.cells + $data.scenes + $data.partner_dialogues + $data.narrations)) {
    $row.action_id = 'match_partner'
}
foreach ($scene in $data.scenes) {
    if ($scene.reaction_id -notin 'normal','confused') { continue }
    $picture = if ($scene.reaction_id -eq 'normal') { 'B' } else { 'C' }
    $file = $scene.variants[0].image
    if ($file -notmatch '^images/cell-\d+\.png$') { throw 'Unexpected fixture image' }
    Copy-Item (Join-Path $repo "Docs/MaterialComparison/MossThreeReactions/$picture.png") (Join-Path $demo $file) -Force
    $scene.variants[0].dialogue.ja = if ($picture -eq 'B') { 'ゆっくりと合わせますね。' } else { 'もう一度お願いします。' }
}
foreach ($row in $data.partner_dialogues) { $row.lines[0].ja = 'この動きに合わせてみましょう。' }
foreach ($row in $data.narrations) {
    $row.lines[0].ja = if ($row.position -eq 'before') { 'カウンター越しに手を上げた。' } else { '二人の手がゆっくりと動いた。' }
}
$data | ConvertTo-Json -Depth 40 | Set-Content $manifest -Encoding utf8NoBOM

$summary = foreach ($size in '1600x900','1024x768','1400x900','1280x720','1920x1080') {
    $w,$h = $size.Split('x')
    $dir = Join-Path $root $size
    New-Item -ItemType Directory $dir | Out-Null
    $checks = 0
    foreach ($stage in 'v4-floor','v4-seating','v4-visit','v4-counter') {
        $package = if ($stage -eq 'v4-floor') { Join-Path $source 'manifest.json' } else { $manifest }
        $save = if ($stage -eq 'v4-counter') { 'v4-visit' } else { $stage }
        $report = Join-Path $dir "$stage.json"
        $p = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
            '-screen-fullscreen','0','-screen-width',$w,'-screen-height',$h,
            '--manifest',('"' + $package + '"'),'--service-save-stage',$stage,
            '--service-save-root',('"' + $dir + '/' + $save + '-saves"'),
            '--service-save-report',('"' + $report + '"'),'-logFile',('"' + $dir + '/' + $stage + '.log"'))
        if (!$p.WaitForExit(90000)) { Stop-Process -Id $p.Id; throw "Timeout $dir/$stage" }
        if ($p.ExitCode -ne 0) { throw "See $dir/$stage.log" }
        $result = Get-Content $report -Raw | ConvertFrom-Json
        if (!$result.allPassed) { throw "Failed $report" }
        $checks += $result.checks.Count
    }
    $captures = @(Get-ChildItem $dir -File -Filter '*.png')
    if ($captures.Count -ne 15) { throw "Unexpected screenshot count in $dir" }
    foreach ($file in $captures) {
        $bitmap = [Drawing.Bitmap]::new($file.FullName)
        try {
            if ($bitmap.Width -ne $w -or $bitmap.Height -ne $h) { throw "Wrong size $file" }
            $colors = [Collections.Generic.HashSet[int]]::new()
            for ($x=20; $x -lt $w; $x+=60) {
                for ($y=20; $y -lt $h; $y+=60) { [void]$colors.Add($bitmap.GetPixel($x,$y).ToArgb()) }
            }
            if ($colors.Count -lt 12) { throw "Empty screenshot $file" }
        } finally { $bitmap.Dispose() }
    }
    Write-Host "$size passed"
    [ordered]@{size=$size;checks=$checks;captures=$captures.Count}
}
$summary | ConvertTo-Json | Set-Content (Join-Path $root 'summary.json')

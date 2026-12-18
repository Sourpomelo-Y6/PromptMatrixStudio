#requires -Version 7.0
param([ValidateSet('1600x900','1280x720','1024x768','1400x900','1920x1080')][string]$Size='1600x900', [switch]$CompareWpf)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$root=Join-Path $repo ('TestResults/UnityRule2-'+[guid]::NewGuid().ToString('N'))
$exe=Join-Path $repo 'TestResults/UnityBuild/Latest/PromptMatrixGame.exe'
if (!(Test-Path $exe)) { throw 'Build the Debug Player with VerifyUnityGame.ps1 first.' }
& (Join-Path $PSScriptRoot 'VerifyIndependentExport.ps1') -RunDirectory $root
$manifest=Join-Path $root 'v2-single/manifest.json'
$data=Get-Content $manifest -Raw | ConvertFrom-Json
$sample=Join-Path $repo 'Docs/MaterialComparison'
$match=(Get-Content (Join-Path $sample 'MossThreeReactions/manifest.json') -Raw | ConvertFrom-Json).scenes
$intense=Get-Content (Join-Path $sample 'NormalPlay/scenes.json') -Raw | ConvertFrom-Json
$data.characters[0].name='花音'
$data.characters[1].name='佐藤'
$data.interaction_types[0].name='手の動きをまねる'
# Test-only stand-ins for cells not covered by the published samples.
foreach ($scene in $data.scenes) {
    $reaction=$scene.reaction_id
    $variant=$scene.variants[0]
    if ($scene.action_id -eq 'move_intensely' -and $reaction -in 'normal','confused') {
        $row=$intense | Where-Object reaction_id -eq $reaction
        $source=Join-Path $sample "NormalPlay/$($row.image)"
        $speech=$row.dialogue
        $description=$row.narration
    } else {
        $key=if ($reaction -in 'refuse','confused') { $reaction } else { 'normal' }
        $row=($match | Where-Object reaction_id -eq $key).variants[0]
        $source=Join-Path $sample "MossThreeReactions/$($row.image)"
        $speech=$row.dialogue.ja
        $description=$row.narration.ja
        if ($reaction -eq 'refuse') {
            $speech='少し休ませてください。'
            $description='花音は手のひらを上げ、動きを止めた。'
        }
    }
    $variant.dialogue.ja=$speech
    Copy-Item -LiteralPath $source -Destination (Join-Path $root "v2-single/$($variant.image)") -Force
    $cell=@{interaction_type_id=$scene.interaction_type_id;action_id=$scene.action_id;reaction_id=$reaction}
    $data.narrations+=($cell+@{character_id=$scene.character_id;position='after';lines=@(@{ja=$description})})
    if ($scene.action_id -eq 'move_intensely' -and $reaction -eq 'confused') {
        $data.partner_dialogues+=($cell+@{character_id=$data.characters[1].character_id;lines=@(@{ja='今度は少し速くしてみますね。'})})
    }
}
$data | ConvertTo-Json -Depth 20 | Set-Content $manifest
$width,$height=$Size.Split('x')
if ($CompareWpf) { & (Join-Path $PSScriptRoot 'CompareRule2Visits.ps1') -Root $root }
$log=Join-Path $root 'player.log'
Write-Output "Unity rule 2 verification: $root"
$process=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
    '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,'-logFile',('"' + $log + '"'),
    '--verify-rule2',('"' + $root + '"'))
if (!$process.WaitForExit(90000)) { Stop-Process -Id $process.Id; throw "Timeout: $log" }
if ($process.ExitCode -ne 0 -or !(Select-String -Path $log -SimpleMatch 'PROMPT_MATRIX_RULE2_SCREEN_OK')) {
    throw "Unity verification failed: $log"
}
if ($CompareWpf) { & (Join-Path $PSScriptRoot 'CompareRule2Visits.ps1') -Root $root -CheckPlayer }
Add-Type -AssemblyName System.Drawing
foreach ($name in 'choice','result','recovery','history','finished','replay') {
    $image=[Drawing.Bitmap]::new((Join-Path $root "$name.png"))
    try {
        if ($image.Width -ne $width -or $image.Height -ne $height) { throw "Unexpected resolution: $name" }
        $colors=[Collections.Generic.HashSet[int]]::new()
        for ($x=0;$x -lt $width;$x+=30) {
            for ($y=0;$y -lt $height;$y+=30) { $null=$colors.Add($image.GetPixel($x,$y).ToArgb()) }
        }
        if ($colors.Count -lt 12) { throw "Blank screenshot: $name" }
    } finally { $image.Dispose() }
}
"Rule 2 Debug Player passed, six screenshots at $Size"

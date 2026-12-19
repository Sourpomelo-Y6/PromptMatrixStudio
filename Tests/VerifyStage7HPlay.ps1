#requires -Version 7.0
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$Id,
      [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string]$Size='1600x900')
$width,$height=$Size.Split('x')
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference='Stop'
$results=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
$source="$results/H1-$Id"
$hash=(Get-Content "$source/summary.json" -Raw | ConvertFrom-Json).manifest
$exe="$results/UnityBuild/Latest/PromptMatrixGame.exe"
$root="$results/H2-$([guid]::NewGuid().ToString('N').Substring(0,12))"
New-Item -ItemType Directory $root | Out-Null
Write-Host $root
$rows=foreach($case in 'A','B','C','D','E','Conflict'){
    $dir="$root/$case"
    New-Item -ItemType Directory $dir | Out-Null
    Copy-Item -LiteralPath "$source/package" -Destination "$dir/package" -Recurse
    if((Get-FileHash "$dir/package/manifest.json").Hash -ne $hash){throw 'Manifest mismatch'}
    $slot="$dir/$hash.json"
    if($case -in 'C','D','E'){Copy-Item -LiteralPath "$source/$case/$hash.json" -Destination $slot}
    $stages=switch($case){C {'h5-close','h2-C'} D {'h2-D','h2-resume'} Conflict {'h2-conflict'} default {"h2-$case"}}
    $checks=0
    foreach($stage in $stages){
        $report="$dir/$stage.json"
        $player=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList @(
            '-screen-fullscreen','0','-screen-width',$width,'-screen-height',$height,
            '--service-save-stage',"g6-$stage",'--service-save-root',('"' + $dir + '"'),
            '--service-save-report',('"' + $report + '"'),'-logFile',('"' + "$dir/$stage.log" + '"'))
        if(!$player.WaitForExit(90000)){ Stop-Process -Id $player.Id; throw "Timeout $stage" }
        if($player.ExitCode -ne 0){throw "See $dir/$stage.log"}
        $result=Get-Content $report -Raw|ConvertFrom-Json
        if(!$result.allPassed -or !$result.checks.Count){throw $stage}
        $checks+=$result.checks.Count
        if($stage -eq 'h5-close' -and (Get-FileHash $slot).Hash -ne (Get-FileHash "$source/C/$hash.json").Hash){throw 'Confirmation saved prematurely'}
        if($stage -eq 'h2-D' -and (Get-FileHash $slot).Hash -ne (Get-FileHash "$source/D/$hash.json").Hash){throw 'Unread file changed'}
    }
    $save=Get-Content $slot -Raw|ConvertFrom-Json
    $actual="$($save.generation)/$($save.active.Count)/$($save.receipts.Count)/$($save.receipts.satisfaction)/$($save.receipts.fee)"
    $expected=@{A='12/0/1/96/700';B='3/0/1/-1/0';C='7/0/1/25/160';D='12/0/1/96/700';E='12/0/1/96/700';Conflict='10/1/0//'}
    if($actual -ne $expected[$case]){throw "$case $actual"}
    $shots=@(Get-ChildItem $dir -Filter '*.png')
    if($shots.Count -ne @{A=6;B=8;C=5;D=6;E=2;Conflict=5}[$case]){throw "Screens $case"}
    foreach($shot in $shots){
        $picture=[Drawing.Bitmap]::new($shot.FullName)
        try {
            if($picture.Width -ne $width -or $picture.Height -ne $height){throw "Size $shot"}
            $colors=[Collections.Generic.HashSet[int]]::new()
            for($x=10;$x -lt $picture.Width;$x+=8){
                for($y=10;$y -lt $picture.Height;$y+=8){[void]$colors.Add($picture.GetPixel($x,$y).ToArgb())}
            }
            if($colors.Count -lt 12){throw "Blank $shot"}
        }finally{$picture.Dispose()}
    }
    Write-Host "$case $checks $actual"
    [pscustomobject]@{Case=$case;Checks=$checks;Screens=$shots.Count;Ledger=$actual;Source=$Id;Size=$Size}
}
$rows | Export-Csv "$root/results.csv"

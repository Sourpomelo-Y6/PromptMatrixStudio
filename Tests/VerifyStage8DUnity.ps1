#requires -Version 7
param([string]$UnityPath='C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe')
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$results="$repo/TestResults"
$id=[guid]::NewGuid().ToString('N')
$root="$results/8D-$id"
New-Item -ItemType Directory $root | Out-Null
Write-Host $root
$legacy='I5-legacy-0c790a7fb4fb'
$packages=@("$legacy/moved-service-package","$legacy/service-v4","G6-e5035a4e9514/package","I5-3dfab86d04b2/package")
$slots=@("$legacy/service-restart-saves","$legacy/service-v4-saves","G6-e5035a4e9514","I5-3dfab86d04b2/format4")
$hashes=@{}
foreach($n in 1..4){
    Copy-Item -LiteralPath "$results/$($packages[$n-1])" -Destination "$root/$n" -Recurse
    $path="$root/$n/manifest.json"
    if($n -eq 1){
        # VerifyServiceSave appends a newline to the moved copy after testing relocation.
        $bytes=[IO.File]::ReadAllBytes($path)
        [IO.File]::WriteAllBytes($path,$bytes[0..($bytes.Length-1-[Environment]::NewLine.Length)])
    }
    $file=(Get-FileHash $path).Hash.ToLowerInvariant()+'.json'
    Copy-Item -LiteralPath "$results/$($slots[$n-1])/$file" -Destination $root
    if($n -eq 4){
        New-Item -ItemType Directory "$root/format4" | Out-Null
        Move-Item -LiteralPath "$root/$file" -Destination "$root/format4"
        $file="format4/$file"
    }
    $hashes[$file]=(Get-FileHash "$root/$file").Hash
}
# Optional previous build fixture. Keep the original three files unchanged.
$prior="$results/8D-ec920c92d570471394ac0caca7cbbd58"
if(Test-Path -LiteralPath $prior){
    New-Item -ItemType Directory "$root/prior" | Out-Null
    Get-ChildItem -LiteralPath $prior -Filter '*.floor5*' -File | Copy-Item -Destination "$root/prior"
}
# Extend the copied package only. Share the same small mock images across four employees.
Copy-Item -LiteralPath "$root/4" -Destination "$root/multi" -Recurse
$path="$root/multi/manifest.json"
$json=Get-Content $path -Raw
$data=$json | ConvertFrom-Json
foreach($i in 2..4){
    $extra=$json.Replace('"staff"',('"staff'+$i+'"')) | ConvertFrom-Json
    $employee=$extra.characters | Where-Object character_type -eq employee
    $employee.name="Staff $i"
    $data.characters+=@($employee)
    $data.scope.cells+=$extra.scope.cells
    $data.scenes+=$extra.scenes
    $data.narrations+=$extra.narrations
    $data.switch_outs+=$extra.switch_outs
}
$data | ConvertTo-Json -Depth 32 | Set-Content $path -Encoding utf8NoBOM
$env:PROMPT_MATRIX_FLOOR_RUN=$id
try {
    $p=Start-Process -FilePath $UnityPath -WindowStyle Hidden -PassThru -ArgumentList @(
        '-batchmode','-quit','-projectPath',('"'+$repo+'/UnityGame"'),'-executeMethod',
        'PromptMatrixGame.FloorSaveVerification.Verify','-logFile',('"'+$root+'/editor.log"'))
    if(!$p.WaitForExit(240000) -or $p.ExitCode -ne 0){throw "Check $root/editor.log"}
} finally { Remove-Item Env:PROMPT_MATRIX_FLOOR_RUN }
foreach($file in $hashes.Keys){
    if((Get-FileHash "$root/$file").Hash -ne $hashes[$file]){throw "Legacy file changed: $file"}
}
Get-Content "$root/verified.txt"

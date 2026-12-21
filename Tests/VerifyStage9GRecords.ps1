#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^9F-[0-9a-f]{12}$')][string]$Run)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Join-Path (Split-Path $PSScriptRoot -Parent) "TestResults/$Run"
$fp=(Get-FileHash "$root/package/manifest.json").Hash.ToLowerInvariant()
$reference=@{}
# This independent decoder is specific to the four-day 9-F fixture and business format 2.
foreach($size in '1024x768','1280x720','1400x900','1600x900','1920x1080'){
    if(!(Test-Path -LiteralPath "$root/$size/f9-resume.txt")){throw "Incomplete Player run: $size"}
}
function Assert-Record([bool]$ok,[string]$field){
    if(!$ok){throw "$size day $day visit $visit : $field"}
}
$records=foreach($size in '1024x768','1280x720','1400x900','1600x900','1920x1080'){
    $day=$visit=0
    $files=@(Get-ChildItem "$root/$size/Businesses/$fp" -File -Filter '*.business')
    Assert-Record ($files.Count -eq 1) 'slot'
    $path=$files[0].FullName
    $raw=[IO.File]::ReadAllBytes($path)
    $data=[byte[]]$raw[0..($raw.Length-33)]
    $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data))
    Assert-Record ($hash -ceq [Convert]::ToHexString($raw[($raw.Length-32)..($raw.Length-1)]) -and
        $hash -ceq [Convert]::ToHexString([IO.File]::ReadAllBytes("$path.lock")) -and
        (Get-FileHash $path).Hash -eq (Get-FileHash "$path.bak").Hash) 'checksum, stamp or mirror'
    $r=[IO.BinaryReader]::new([IO.MemoryStream]::new($data))
    try {
        Assert-Record ($r.ReadInt32() -eq 2 -and $r.ReadString() -ceq $fp -and
            [guid]::new($r.ReadBytes(16)).ToString('N') -eq $files[0].BaseName) 'identity'
        $generation=$r.ReadInt64()
        Assert-Record ($r.ReadByte() -eq 2 -and $r.ReadInt64() -eq 12930 -and
            $r.ReadInt32() -eq 4 -and $r.ReadInt32() -eq 2) 'posted balance, days or purchase'
        $balance=1000
        $expected=12 # initial preparation, four opens and closes, three next-day transitions
        foreach($day in 1..4){
            Assert-Record ($r.ReadInt32() -eq $day -and $r.ReadInt32() -eq 4) 'day or seats'
            $length=$r.ReadInt32()
            $end=$r.BaseStream.Position+$length
            Assert-Record ($r.ReadInt32() -eq 5 -and $r.ReadInt32() -eq 3 -and $r.ReadString() -ceq $fp -and
                $r.ReadUInt32() -eq $day+1) 'floor header'
            $expected+=$r.ReadInt32()
            $bytes=$r.ReadInt32()
            [void]$r.BaseStream.Seek($bytes,1)
            $cap=if($day -eq 1){2}else{3}
            Assert-Record ($r.ReadInt32() -eq 4 -and $r.ReadInt32() -eq 20 -and $r.ReadInt32() -eq $cap -and
                $r.ReadInt32() -eq 4 -and $r.ReadInt32() -eq 8) 'floor conditions'
            $times=1..8 | ForEach-Object {$r.ReadInt32()}
            Assert-Record (($times -join ',') -eq '0,0,3,5,8,10,13,16') 'arrival schedule'
            Assert-Record ($r.ReadInt32() -eq 20 -and $r.ReadInt32() -eq 8) 'closing'
            $ids=[Collections.Generic.HashSet[guid]]::new()
            $total=$paid=0
            foreach($visit in 1..8){
                $id=[guid]::new($r.ReadBytes(16))
                $guest=$r.ReadString()
                Assert-Record ($id -ne [guid]::Empty -and $ids.Add($id) -and $r.ReadInt32() -eq $times[$visit-1]) 'ID or arrival'
                $status=$r.ReadInt32()
                $seat=$r.ReadInt32()
                $staff=''
                $turns=$fee=0
                if($day -lt 4){
                    Assert-Record ($status -eq 5 -and $seat -in 1..4) 'completed'
                    $staff=$r.ReadString()
                    [void]$r.ReadInt32()
                    [void]$r.ReadInt32()
                    [void]$r.ReadString()
                    [void]$r.ReadBoolean()
                    $turns=$r.ReadInt32()
                    Assert-Record ($turns -in 1..10) 'turns'
                    [void]$r.ReadBytes(24) # stamina, seed, intimacy, excitement, burden, end
                    for($i=0;$i -lt $turns;$i++){
                        [void]$r.ReadString()
                        [void]$r.ReadString()
                        [void]$r.ReadString()
                        [void]$r.ReadInt32()
                    }
                    [void]$r.ReadInt32()
                    $fee=$r.ReadInt32()
                    Assert-Record ($fee -gt 0 -and $fee -eq $r.ReadInt32()) 'receipt'
                    $total+=$fee
                    $paid++
                }else{Assert-Record ($status -eq 3 -and $seat -eq 0) 'timeout'}
                $key="$day/$visit"
                $value="$guest/$staff/$seat/$turns/$status/$fee"
                if($reference.ContainsKey($key)){Assert-Record ($reference[$key] -ceq $value) 'resolution mismatch'}
                $reference[$key]=$value
                [pscustomobject]@{Size=$size;Day=$day;Visit=$visit;Id=$id;Guest=$guest;Staff=$staff;Seat=$seat;Turns=$turns;Status=$status;Fee=$fee}
            }
            Assert-Record ($r.ReadInt32() -eq $paid -and $r.ReadInt32() -eq $total) 'floor sum'
            if($day -lt 4){Assert-Record ($r.ReadByte() -eq 2 -and $r.ReadInt32() -eq 1) 'auto'}
            $cost=@(300,850,350,350)[$day-1]
            Assert-Record ($r.BaseStream.Position -eq $end -and $r.ReadInt64() -eq $balance -and
                $r.ReadInt64() -eq $total -and $r.ReadInt64() -eq $cost) 'daily ledger'
            $balance+=$total-$cost
            Assert-Record ($balance -eq $r.ReadInt64() -and $balance -eq @(5220,9070,13280,12930)[$day-1]) 'carry'
        }
        Assert-Record ($generation -eq $expected -and $r.BaseStream.Position -eq $data.Length) 'generation or trailing data'
    }finally{$r.Dispose()}
}
$records | Export-Csv "$root/visits.csv"
$records | Where-Object Size -eq '1024x768' | Group-Object Day | ForEach-Object {"Day $($_.Name): $($_.Group.Fee -join '/')"}
"Verified $($records.Count) visit records"

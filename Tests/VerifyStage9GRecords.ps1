#requires -Version 7
param([Parameter(Mandatory)][ValidatePattern('^(9F|10G)-[0-9a-f]{12}$')][string]$Run)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Join-Path (Split-Path $PSScriptRoot -Parent) "TestResults/$Run"
$fp=(Get-FileHash "$root/package/manifest.json").Hash.ToLowerInvariant()
$reference=@{}
# Decode both Player fixtures independently of the game. Preserve the original format 2 check.
$growth=$Run.StartsWith('10G-')
$last=if($growth){5}else{4}
$stage=if($growth){'g10'}else{'f9'}
$final=if($growth){23070}else{12930}
$purchase=if($growth){0}else{2}
foreach($size in '1024x768','1280x720','1400x900','1600x900','1920x1080'){
    if(!(Test-Path -LiteralPath "$root/$size/$stage-resume.txt")){throw "Incomplete Player run: $size"}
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
        $version=$r.ReadInt32()
        Assert-Record (($version -eq 3 -or (!$growth -and $version -eq 2)) -and $r.ReadString() -ceq $fp -and
            [guid]::new($r.ReadBytes(16)).ToString('N') -eq $files[0].BaseName) 'identity'
        $generation=$r.ReadInt64()
        Assert-Record ($r.ReadByte() -eq 2 -and $r.ReadInt64() -eq $final -and
            $r.ReadInt32() -eq $last -and $r.ReadInt32() -eq $purchase) 'posted balance, days or purchase'
        $balance=1000
        if($version -eq 3){Assert-Record ($r.ReadInt32() -eq 3 -and $r.ReadInt32() -eq 1) 'rule and start'}
        $policy=if($version -eq 3){3}else{1}
        $expected=3*$last
        foreach($day in 1..$last){
            Assert-Record ($r.ReadInt32() -eq $day -and $r.ReadInt32() -eq 4) 'day or seats'
            $preferences=@{}
            if($version -eq 3){
                Assert-Record ($r.ReadInt32() -eq $day) 'opening day'
                $skills=$r.ReadInt32()
                Assert-Record ($skills -in 0..16) 'skill count'
                $opening=@()
                for($i=0;$i -lt $skills;$i++){$opening+=$r.ReadString()+'/'+$r.ReadString()}
                $regulars=$r.ReadInt32()
                Assert-Record ($regulars -in 0..2 -and ($day -gt 3 -or !$regulars)) 'regular count'
                for($i=0;$i -lt $regulars;$i++){
                    $guest=$r.ReadString()
                    Assert-Record ($r.ReadInt32() -eq 3) 'first regular day'
                    $preferences[$guest]=$r.ReadString()
                    $opening+=$guest+'/'+$preferences[$guest]
                }
                if($growth -and $day -ge 4){
                    Assert-Record ($preferences.match -eq 'staff' -and $preferences.other -eq 'staff2') 'preferences'
                }
                $key="opening/$day"
                if($reference.ContainsKey($key)){Assert-Record ($reference[$key] -ceq ($opening -join ',')) 'opening mismatch'}
                $reference[$key]=$opening -join ','
            }
            $length=$r.ReadInt32()
            $end=$r.BaseStream.Position+$length
            Assert-Record ($r.ReadInt32() -eq 5 -and $r.ReadInt32() -eq 3 -and $r.ReadString() -ceq $fp -and
                $r.ReadUInt32() -eq $day+1) 'floor header'
            $expected+=$r.ReadInt32()
            $bytes=$r.ReadInt32()
            [void]$r.BaseStream.Seek($bytes,1)
            $cap=if(!$purchase -or $day -eq 1){2}else{3}
            Assert-Record ($r.ReadInt32() -eq 4 -and $r.ReadInt32() -eq 20 -and $r.ReadInt32() -eq $cap -and
                $r.ReadInt32() -eq 4 -and $r.ReadInt32() -eq 8) 'floor conditions'
            $times=1..8 | ForEach-Object {$r.ReadInt32()}
            Assert-Record (($times -join ',') -eq '0,0,3,5,8,10,13,16') 'arrival schedule'
            Assert-Record ($r.ReadInt32() -eq 20 -and $r.ReadInt32() -eq 8) 'closing'
            $ids=[Collections.Generic.HashSet[guid]]::new()
            $total=$paid=0
            $rows=foreach($visit in 1..8){
                $id=[guid]::new($r.ReadBytes(16))
                $guest=$r.ReadString()
                Assert-Record ($id -ne [guid]::Empty -and $ids.Add($id) -and $r.ReadInt32() -eq $times[$visit-1]) 'ID or arrival'
                $status=$r.ReadInt32()
                $seat=$r.ReadInt32()
                $staff=''
                $score=-1
                $actions=[ordered]@{}
                $turns=$fee=0
                if($growth -or $day -lt 4){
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
                        $type=$r.ReadString()
                        $reaction=$r.ReadString()
                        if($reaction){$actions[$type]=1+[int]$actions[$type]}
                        [void]$r.ReadString()
                        [void]$r.ReadInt32()
                    }
                    $score=$r.ReadInt32()
                    $fee=$r.ReadInt32()
                    Assert-Record ($fee -gt 0 -and $fee -eq $r.ReadInt32()) 'receipt'
                    $total+=$fee
                    $paid++
                }else{Assert-Record ($status -eq 3 -and $seat -eq 0) 'timeout'}
                $key="$day/$visit"
                $value="$guest/$staff/$seat/$turns/$status/$fee"
                if($reference.ContainsKey($key)){Assert-Record ($reference[$key] -ceq $value) 'resolution mismatch'}
                $reference[$key]=$value
                [pscustomobject]@{Size=$size;Day=$day;Visit=$visit;Id=$id;Guest=$guest;Staff=$staff;Seat=$seat;Turns=$turns;Status=$status;Fee=$fee;Score=$score;Actions=$actions;Advice='';Preferred='';Fallback=0;Reason=0;Skill=''}
            }
            Assert-Record ($r.ReadInt32() -eq $paid -and $r.ReadInt32() -eq $total) 'floor sum'
            if($growth -or $day -lt 4){Assert-Record ($r.ReadByte() -eq 2 -and $r.ReadInt32() -eq $policy) 'auto'}
            $cost=if($growth){300}else{@(300,850,350,350)[$day-1]}
            Assert-Record ($r.BaseStream.Position -eq $end -and $r.ReadInt64() -eq $balance -and
                $r.ReadInt64() -eq $total -and $r.ReadInt64() -eq $cost) 'daily ledger'
            $balance+=$total-$cost
            Assert-Record ($balance -eq $r.ReadInt64() -and ($growth -or $balance -eq @(5220,9070,13280,12930)[$day-1])) 'carry'
            if($version -eq 3){
                Assert-Record ($r.ReadInt32() -eq 8) 'daily count'
                foreach($row in $rows){
                    $visit=$row.Visit
                    $fee=if($row.Status -eq 5){$row.Fee}else{-1}
                    Assert-Record ([guid]::new($r.ReadBytes(16)) -eq $row.Id -and $r.ReadString() -ceq $row.Guest -and
                        $r.ReadByte() -eq $row.Status -and $r.ReadString() -ceq $row.Staff -and
                        $r.ReadInt32() -eq $fee -and $r.ReadInt32() -eq $row.Score) 'posted receipt'
                    $row.Advice=$r.ReadString()
                    $row.Reason=$r.ReadByte()
                    $row.Skill=$r.ReadString()
                    $row.Preferred=$r.ReadString()
                    $row.Fallback=$r.ReadByte()
                    if($row.Status -eq 5){
                        Assert-Record ($row.Preferred -ceq [string]$preferences[$row.Guest]) 'opening request'
                        if($growth -and $day -eq 5 -and $visit -eq 1){
                            Assert-Record ($row.Fallback -eq 4 -and $row.Advice -ceq 'staff' -and $row.Staff -ceq 'staff2') 'manual choice'
                        }else{Assert-Record ($row.Advice -ceq $row.Staff) 'automatic choice'}
                    }
                    Assert-Record ($r.ReadInt32() -eq $row.Actions.Count) 'action groups'
                    foreach($type in $row.Actions.Keys){
                        Assert-Record ($r.ReadString() -ceq $type -and $r.ReadInt32() -eq $row.Actions[$type]) 'action count'
                    }
                    $key="advice/$day/$visit"
                    $value=$row.Score,$row.Advice,$row.Skill,$row.Reason,$row.Preferred,$row.Fallback -join '/'
                    if($reference.ContainsKey($key)){Assert-Record ($reference[$key] -ceq $value) 'advice mismatch'}
                    $reference[$key]=$value
                }
            }
            if($growth){
                Assert-Record ($total -eq @(4520,5000,4950,4900,4200)[$day-1]) 'growth sales'
                $requests=@($rows | Where-Object Preferred -ne '')
                $met=@($requests | Where-Object {$_.Staff -ceq $_.Preferred})
                $busy=@($requests | Where-Object Fallback -eq 1)
                Assert-Record ($requests.Count -eq @(0,0,0,8,8)[$day-1] -and
                    $met.Count -eq @(0,0,0,4,0)[$day-1] -and
                    $busy.Count -eq @(0,0,0,4,7)[$day-1]) 'regular service'
            }
            foreach($row in $rows){
                $row.Actions=($row.Actions.GetEnumerator() | ForEach-Object {"$($_.Key)=$($_.Value)"}) -join ','
                $row
            }
        }
        Assert-Record ($balance -eq $final -and $generation -eq $expected -and $r.BaseStream.Position -eq $data.Length) 'generation or trailing data'
    }finally{$r.Dispose()}
}
$records | Export-Csv "$root/visits.csv"
$records | Where-Object Size -eq '1024x768' | Group-Object Day | ForEach-Object {"Day $($_.Name): $($_.Group.Fee -join '/')"}
"Verified $($records.Count) visit records"

#requires -Version 7
param(
    [Parameter(Mandatory)][ValidatePattern('^1[23456]H-[0-9a-f]{12}$')][string]$Run,
    [ValidatePattern('^1[23456]H-[0-9a-f]{12}$')][string]$Reference='12H-13ff9e09d7dc',
    [ValidateSet('1024x768','1280x720','1400x900','1600x900','1920x1080')][string[]]$Sizes=@('1024x768','1280x720','1400x900','1600x900','1920x1080')
)
$ErrorActionPreference='Stop'
$affinity=$Run.StartsWith('16H-')
$training=$Run.StartsWith('15H-')
$equipment=$Run.StartsWith('13H-')
$policies=$Run.StartsWith('14H-')
if ($Run.Substring(0,3) -ne $Reference.Substring(0,3)) { throw 'Different screen versions' }
$count=if ($affinity) {17} elseif ($training) {15} elseif ($policies) {18} elseif ($equipment) {19} else {14}
$header=if ($affinity) {'^(01|02|04|13)-'} elseif ($training) {'^(02|03|04|05|07|13|14|15)-'} elseif ($policies) {'^(01|02|03|04|05|06|18)-'} elseif ($equipment) {'^(01|02|03|04|05|07|10|11|16)-'} else {'^(02|03|05|07|09|11)-'}
if ($Run -eq $Reference) { throw 'Specify separate runs' }
$root=Join-Path (Split-Path $PSScriptRoot -Parent) TestResults
Add-Type -AssemblyName System.Drawing
Add-Type @'
public static class Stage12Pixels {
    public static int[] Diff(byte[] a, byte[] b, int w, int h) {
        int l=w,t=h,r=-1,d=-1,n=0;
        for(int i=0;i<a.Length;i+=4) {
            if(a[i]==b[i] && a[i+1]==b[i+1] && a[i+2]==b[i+2] && a[i+3]==b[i+3]) continue;
            int x=i/4%w,y=i/4/w;
            if(x<l)l=x;
            if(x>r)r=x;
            if(y<t)t=y;
            if(y>d)d=y;
            n++;
        }
        return new[]{l,t,r,d,n};
    }
}
'@
function Read-Pixels($path,$w,$h) {
    $image=[Drawing.Bitmap]::new($path)
    try {
        if ($image.Width -ne $w -or $image.Height -ne $h) { throw $path }
        $bits=$image.LockBits([Drawing.Rectangle]::new(0,0,$w,$h),'ReadOnly','Format32bppArgb')
        try {
            $bytes=[byte[]]::new($w*$h*4)
            [Runtime.InteropServices.Marshal]::Copy($bits.Scan0,$bytes,0,$bytes.Length)
            return ,$bytes
        } finally { $image.UnlockBits($bits) }
    } finally { $image.Dispose() }
}
$rows=foreach ($size in $Sizes) {
    $w,$h=($size.Split('x') -as [int[]])
    $files=@(Get-ChildItem "$root/$Reference/$size/*.png")
    if ($files.Count -ne $count) { throw $size }
    foreach ($file in $files) {
        $a=Read-Pixels $file.FullName $w $h
        $b=Read-Pixels "$root/$Run/$size/$($file.Name)" $w $h
        $l,$t,$r,$d,$n=[Stage12Pixels]::Diff($a,$b,$w,$h)
        $ok=($n -eq 0 -or ($file.Name -match $header -and $l -ge .59*$w -and $r -lt .945*$w -and $t -ge .025*$h -and $d -lt .061*$h))
        [pscustomobject]@{Size=$size;File=$file.Name;Pixels=$n;Left=$l;Top=$t;Right=$r;Bottom=$d;Pass=$ok}
    }
}
$rows | Export-Csv "$root/$Run/comparison.csv"
if ($rows | Where-Object { !$_.Pass }) { $rows | Where-Object { !$_.Pass } | Format-Table; throw 'Unexpected differences' }
"PASS $($rows.Count) screenshots, $(@($rows | Where-Object Pixels -eq 0).Count) identical"

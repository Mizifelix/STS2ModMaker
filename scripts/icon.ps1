Add-Type -AssemblyName System.Drawing
function Polygon($brush,[int[]]$v) {
    $p = for ($i=0; $i -lt $v.Length; $i+=2) {[Drawing.Point]::new($v[$i],$v[$i+1])}
    $g.FillPolygon($brush,[Drawing.Point[]]$p)
}
$path = Join-Path $PSScriptRoot '..\src\STS2ModMaker.App\spire.ico'
$w = [IO.BinaryWriter]::new([IO.File]::Create($path))
$sizes = 16,24,32,48,64,128,256
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Length)
$offset = 6+16*$sizes.Length
$all = @()
foreach($s in $sizes) {
    $bmp = [Drawing.Bitmap]::new($s,$s)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($s/256.0,$s/256.0)
    $gold = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#e8b569'))
    $dark = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#111a23'))
    $teal = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#70e5d4'))
    Polygon $gold (128,1,237,60,237,188,128,255,19,188,19,60)
    Polygon $dark (128,13,226,67,226,182,128,242,30,182,30,67)
    Polygon $gold (128,31,153,111,143,119,170,165,157,163,197,187,60,187,99,163,86,165,113,118,103,111)
    Polygon $teal (128,31,128,183,60,187,99,163,86,165,113,118,103,111)
    Polygon $dark (128,108,143,139,128,157,113,139)
    Polygon $gold (128,222,111,202,145,202)
    foreach($x in 68,188){Polygon $teal ($x,65,($x+7),85,($x+18),90,($x+6),96,$x,114,($x-6),96,($x-18),90,($x-7),85)}
    $ms = [IO.MemoryStream]::new()
    $bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $all += ,$bytes
    $w.Write([byte]($s%256)); $w.Write([byte]($s%256)); $w.Write([int16]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$bytes.Length); $w.Write([int]$offset)
    $offset += $bytes.Length
    $g.Dispose(); $bmp.Dispose(); $ms.Dispose(); $gold.Dispose(); $dark.Dispose(); $teal.Dispose()
}
foreach($bytes in $all){$w.Write([byte[]]$bytes)}
$w.Dispose()
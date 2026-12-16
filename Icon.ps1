# Draw an original paper-plane glyph and export multi-size PNG icon resources.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = @(16,20,24,32,40,48,64,96,128,256)
$frames = @()
foreach ($size in $sizes) {
    $img = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($img)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size/100.0,$size/100.0)
    $r = [Drawing.Drawing2D.GraphicsPath]::new()
    $r.AddArc(1,1,42,42,180,90)
    $r.AddArc(57,1,42,42,270,90)
    $r.AddArc(57,57,42,42,0,90)
    $r.AddArc(1,57,42,42,90,90)
    $r.CloseFigure()
    $bg = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(17,0),[Drawing.Point]::new(75,100),[Drawing.Color]::FromArgb(82,158,255),[Drawing.Color]::FromArgb(34,72,236))
    $g.FillPath($bg,$r)
    function Draw-IconFacet([string]$color,[int[]]$coords) {
        $pts = for ($i=0; $i -lt $coords.Length; $i+=2) { [Drawing.Point]::new($coords[$i],$coords[$i+1]) }
        $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
        $g.FillPolygon($brush,[Drawing.Point[]]$pts)
        $brush.Dispose()
    }
    Draw-IconFacet '#9CCBFF' @(36,54,81,19,42,79,38,58)
    Draw-IconFacet '#CDE5FF' @(42,79,47,59,59,61)
    Draw-IconFacet '#FFFFFF' @(13,47,82,18,38,56)
    Draw-IconFacet '#FFFFFF' @(45,60,82,18,67,81)
    $stream = [IO.MemoryStream]::new()
    $img.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $frames += ,$stream.ToArray()
    $stream.Dispose()
    $g.Dispose()
    $img.Dispose()
    $r.Dispose()
    $bg.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'src\GPTLaunch.ico')))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $dim=[byte]($sizes[$i] % 256)
        $writer.Write([byte[]]@($dim,$dim,0,0))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$frames[$i].Length)
        $writer.Write([int]$offset)
        $offset+=$frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
} finally { $writer.Dispose() }

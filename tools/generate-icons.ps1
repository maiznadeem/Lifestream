<#
.SYNOPSIS
  Renders the Lifestream app mark of the 2.2 "Ruby" brand to every icon file the app and the Store package use.
.DESCRIPTION
  Usage: pwsh tools/generate-icons.ps1      (Windows only; run from anywhere; safe to re-run, the output is byte-for-byte the same)

  The mark is drawn from vector geometry in a 256x256 design space on a transparent background (no tile); it is the 32 x 32 mark of
  Theme/Images.xaml (Geometry.LogoCell, LogoDimple, LogoShine, LogoStream) scaled by 8:
    cell    a circle at 128,128 with radius 104, a radial gradient from #F04A63 (centre and origin at 0.4,0.35, radius 0.75) to #A3132F,
            the light theme's Color.LogoStart and Color.LogoEnd
    dimple  an ellipse at 132.8,136, radii 48 x 41.6, in #7E0E25 at 50 % (Color.LogoDimple)
    shine   M54.4,104 A80,80 0 0 1 108.8,50.4, a 14.4 px round-capped stroke in white at 45 %
    stream  M164,209.6 A88,88 0 0 0 216,148, a 16 px round-capped stroke in white at 90 %
  Frames of 20 px and smaller show the cell and its dimple only (an arc would be thinner than a pixel), filling the frame with 1 px of
  padding; the 24 px frame adds the stream arc at a 2 px weight. 32 px and up draw the whole mark.

  Rendering uses WPF (DrawingVisual + RenderTargetBitmap, 96 DPI, Pbgra32, default antialiasing); no window is ever created.

  Writes:
    src/Lifestream.Desktop/Assets/Lifestream.ico            16, 20, 24, 32, 40, 48, 64, 256 px (32-bit, PNG-compressed frames)
    packaging/icon/Lifestream-<size>.png             16, 24, 32, 48, 64, 256, 512
    packaging/store/Assets/StoreLogo.png (50), Square44x44Logo.png (44), Square150x150Logo.png (150, mark at 60%)
  packaging/store/build-msix.ps1 prefers the files in packaging/store/Assets over its generated placeholders.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$assets = Join-Path $root 'src/Lifestream.Desktop/Assets'
$store = Join-Path $root 'packaging/store/Assets'
$pngs = Join-Path $root 'packaging/icon'   # PNG renders for the README and other artwork; not shipped in the app
New-Item -ItemType Directory -Path $pngs -Force | Out-Null
New-Item -ItemType Directory -Force $assets, $store | Out-Null

function New-Frozen($object) { $object.Freeze(); $object }
$cell = New-Frozen (New-Object Windows.Media.EllipseGeometry ((New-Object Windows.Point 128, 128), 104, 104))
$dimple = New-Frozen (New-Object Windows.Media.EllipseGeometry ((New-Object Windows.Point 132.8, 136), 48, 41.6))
$shine = New-Frozen ([Windows.Media.Geometry]::Parse('M54.4,104 A80,80 0 0 1 108.8,50.4'))
$stream = New-Frozen ([Windows.Media.Geometry]::Parse('M164,209.6 A88,88 0 0 0 216,148'))

$fill = New-Object Windows.Media.RadialGradientBrush ([Windows.Media.Color]::FromRgb(0xF0, 0x4A, 0x63)), ([Windows.Media.Color]::FromRgb(0xA3, 0x13, 0x2F))
$fill.GradientOrigin = New-Object Windows.Point 0.4, 0.35
$fill.Center = New-Object Windows.Point 0.4, 0.35
$fill.RadiusX = 0.75; $fill.RadiusY = 0.75
$fill.Freeze()
$dimpleFill = New-Frozen (New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromArgb(128, 0x7E, 0x0E, 0x25)))
function New-Pen([byte]$Alpha, [double]$Width) {
    $brush = New-Frozen (New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromArgb($Alpha, 255, 255, 255)))
    $pen = New-Object Windows.Media.Pen ($brush, $Width)
    $pen.StartLineCap = [Windows.Media.PenLineCap]::Round
    $pen.EndLineCap = [Windows.Media.PenLineCap]::Round
    New-Frozen $pen
}
$shinePen = New-Pen 115 14.4
$streamPen = New-Pen 230 16

# Renders the mark into a size x size PNG. $Scale is the share of the frame the 256 design space occupies (1 = all of it).
function New-MarkPng([int]$Size, [double]$Scale = 1.0) {
    $visual = New-Object Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    if ($Size -le 24) {
        # The cell fills the frame minus 1 px of padding on each side (cell bounds 24..232 in the design space).
        $k = ($Size - 2) / 208.0
        $dc.PushTransform((New-Object Windows.Media.MatrixTransform ($k, 0, 0, $k, (1 - 24 * $k), (1 - 24 * $k))))
        $dc.DrawGeometry($fill, $null, $cell)
        $dc.DrawGeometry($dimpleFill, $null, $dimple)
        if ($Size -ge 24) { $dc.DrawGeometry($null, (New-Pen 230 (2 / $k)), $stream) }
        $dc.Pop()
    } else {
        $s = $Size * $Scale / 256.0
        $offset = $Size * (1 - $Scale) / 2
        $dc.PushTransform((New-Object Windows.Media.MatrixTransform ($s, 0, 0, $s, $offset, $offset)))
        $dc.DrawGeometry($fill, $null, $cell)
        $dc.DrawGeometry($dimpleFill, $null, $dimple)
        $dc.DrawGeometry($null, $shinePen, $shine)
        $dc.DrawGeometry($null, $streamPen, $stream)
        $dc.Pop()
    }
    $dc.Close()
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap ($Size, $Size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object IO.MemoryStream
    $encoder.Save($stream)
    , $stream.ToArray()
}

foreach ($size in 16, 24, 32, 48, 64, 256, 512) {
    [IO.File]::WriteAllBytes((Join-Path $pngs "Lifestream-$size.png"), (New-MarkPng $size))
}

[IO.File]::WriteAllBytes((Join-Path $store 'StoreLogo.png'), (New-MarkPng 50))
[IO.File]::WriteAllBytes((Join-Path $store 'Square44x44Logo.png'), (New-MarkPng 44))
[IO.File]::WriteAllBytes((Join-Path $store 'Square150x150Logo.png'), (New-MarkPng 150 0.6))

# ICO: ICONDIR (6 bytes) + one ICONDIRENTRY (16 bytes) per frame + the PNG frames. Width/height byte 0 means 256.
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = foreach ($size in $sizes) { , (New-MarkPng $size) }
$ico = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$frames[$i].Length); $w.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($frame in $frames) { $w.Write($frame) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $assets 'Lifestream.ico'), $ico.ToArray())

Write-Host "Icons written to $assets and $store"

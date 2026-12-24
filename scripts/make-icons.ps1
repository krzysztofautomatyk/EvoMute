# Draws the EvoMute logo: SVG, PNG and ICO from one description of its shapes. Needs Windows (WPF draws the bitmaps).
#   pwsh scripts/make-icons.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$root = Split-Path $PSScriptRoot
$assets = Join-Path $root 'assets/logo'
New-Item -ItemType Directory -Force $assets | Out-Null

# A microphone between sound waves on a 256 grid. The path language is shared by SVG and WPF.
$capsule = 'M104,76 A24,24 0 0 1 152,76 L152,124 A24,24 0 0 1 104,124 Z'
$strokes = @(
    'M84,118 L84,124 A44,44 0 0 0 172,124 L172,118'   # cradle
    'M128,170 L128,204'                                # stem
    'M100,206 L156,206'                                # base
    'M60,92 L60,148'
    'M36,108 L36,132'
    'M196,92 L196,148'
    'M220,108 L220,132'
)
$width = 14
$blue = '#1D6FE8'
$violet = '#6D3FE0'
$ink = '#1B2A4A'

function Get-Svg([string]$Colour, [bool]$Background) {
    $lines = @('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="EvoMute">')
    if ($Background) {
        $lines += "  <defs><linearGradient id=`"b`" x1=`"0`" y1=`"0`" x2=`"1`" y2=`"1`"><stop offset=`"0`" stop-color=`"$blue`"/><stop offset=`"1`" stop-color=`"$violet`"/></linearGradient></defs>"
        $lines += '  <rect width="256" height="256" rx="56" fill="url(#b)"/>'
    }
    $lines += "  <path d=`"$capsule`" fill=`"$Colour`"/>"
    $lines += "  <g fill=`"none`" stroke=`"$Colour`" stroke-width=`"$width`" stroke-linecap=`"round`">"
    $lines += $strokes | ForEach-Object { "    <path d=`"$_`"/>" }
    $lines += '  </g>', '</svg>'
    return $lines -join "`n"
}

function Get-Png([int]$Size, [string]$Colour, [bool]$Background) {
    $visual = [System.Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([System.Windows.Media.ScaleTransform]::new($Size / 256, $Size / 256))
    if ($Background) {
        $gradient = [System.Windows.Media.LinearGradientBrush]::new(
            [System.Windows.Media.ColorConverter]::ConvertFromString($blue),
            [System.Windows.Media.ColorConverter]::ConvertFromString($violet), 45)
        $dc.DrawRoundedRectangle($gradient, $null, [System.Windows.Rect]::new(0, 0, 256, 256), 56, 56)
    }
    $brush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.ColorConverter]::ConvertFromString($Colour))
    # At small sizes thin lines vanish, so they are drawn heavier.
    $pen = [System.Windows.Media.Pen]::new($brush, $(if ($Size -le 32) { $width * 1.4 } else { $width }))
    $pen.StartLineCap = $pen.EndLineCap = 'Round'
    $dc.DrawGeometry($brush, $null, [System.Windows.Media.Geometry]::Parse($capsule))
    foreach ($stroke in $strokes) { $dc.DrawGeometry($null, $pen, [System.Windows.Media.Geometry]::Parse($stroke)) }
    $dc.Pop()
    $dc.Close()
    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($Size, $Size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [System.IO.MemoryStream]::new()
    $encoder.Save($stream)
    return , $stream.ToArray()
}

# An ICO file holding PNG images.
function Write-Ico([string]$Path, [int[]]$Sizes) {
    $images = foreach ($size in $Sizes) { , (Get-Png $size '#FFFFFF' $true) }
    $writer = [System.IO.BinaryWriter]::new([System.IO.File]::Create($Path))
    try {
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$Sizes.Count)
        $offset = 6 + 16 * $Sizes.Count
        for ($i = 0; $i -lt $Sizes.Count; $i++) {
            $side = [byte]($Sizes[$i] % 256)
            $writer.Write($side); $writer.Write($side); $writer.Write([byte]0); $writer.Write([byte]0)
            $writer.Write([uint16]1); $writer.Write([uint16]32)
            $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
            $offset += $images[$i].Length
        }
        foreach ($image in $images) { $writer.Write([byte[]]$image) }
    }
    finally { $writer.Dispose() }
}

$variants = @(
    @{ Name = 'evomute'; Colour = '#FFFFFF'; Background = $true }
    @{ Name = 'evomute-mark-light'; Colour = $ink; Background = $false }    # for light backgrounds
    @{ Name = 'evomute-mark-dark'; Colour = '#FFFFFF'; Background = $false } # for dark backgrounds
)
foreach ($v in $variants) {
    Set-Content (Join-Path $assets "$($v.Name).svg") (Get-Svg $v.Colour $v.Background) -Encoding utf8NoBOM
    foreach ($size in 64, 256, 512) {
        [System.IO.File]::WriteAllBytes((Join-Path $assets "$($v.Name)-$size.png"), (Get-Png $size $v.Colour $v.Background))
    }
}

# The application, installer and window icon.
Write-Ico (Join-Path $root 'src/EvoMute.App.Wpf/EvoMute.ico') @(16, 20, 24, 32, 40, 48, 64, 128, 256)
"Icons written to $assets and src/EvoMute.App.Wpf/EvoMute.ico"

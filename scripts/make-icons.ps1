# Draws the EvoMute logo: SVG, PNG and ICO from one description of its shapes. Needs Windows (WPF draws the bitmaps).
#   pwsh scripts/make-icons.ps1
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$root = Split-Path $PSScriptRoot
$assets = Join-Path $root 'assets/logo'
New-Item -ItemType Directory -Force $assets | Out-Null

# White bars on a violet tile, on a grid of 64, measured in the approved picture of 3.0 (MASTER.webp). The window draws the
# same bars from Icon.LogoBars in Themes/Icons.xaml. The path language is shared by SVG and WPF.
$strokes = @(
    'M16.1,29.8 L16.1,34.2'
    'M22.8,23.2 L22.8,40.8'
    'M28.9,17.9 L28.9,46.9'
    'M36,26.6 L36,37.4'
    'M42.7,21.3 L42.7,42.7'
    'M49.3,29.8 L49.3,34.2'
)
$width = 3.6
$violet = '#6948DC'
$ink = '#6240C5'

function Get-Svg([string]$Colour, [bool]$Background) {
    $lines = @('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" role="img" aria-label="EvoMute">')
    if ($Background) {
        $lines += "  <rect width=`"64`" height=`"64`" rx=`"17`" fill=`"$violet`"/>"
    }
    $lines += "  <g fill=`"none`" stroke=`"$Colour`" stroke-width=`"$width`" stroke-linecap=`"round`">"
    $lines += $strokes | ForEach-Object { "    <path d=`"$_`"/>" }
    $lines += '  </g>', '</svg>'
    return $lines -join "`n"
}

function Get-Png([int]$Size, [string]$Colour, [bool]$Background) {
    $visual = [System.Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([System.Windows.Media.ScaleTransform]::new($Size / 64, $Size / 64))
    if ($Background) {
        $tile = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.ColorConverter]::ConvertFromString($violet))
        $dc.DrawRoundedRectangle($tile, $null, [System.Windows.Rect]::new(0, 0, 64, 64), 17, 17)
    }
    $brush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.ColorConverter]::ConvertFromString($Colour))
    # At small sizes thin lines vanish, so they are drawn heavier.
    $pen = [System.Windows.Media.Pen]::new($brush, $(if ($Size -le 32) { $width * 1.35 } else { $width }))
    $pen.StartLineCap = $pen.EndLineCap = 'Round'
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

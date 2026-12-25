#requires -Version 7.0
<#
.SYNOPSIS
  Generates the Microsoft Store / MSIX visual assets for EvoMute from the canonical vector logo paths.
  Requires Windows (WPF renders the PNG bitmaps).
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$root = Split-Path $PSScriptRoot
$outDir = Join-Path $root 'packaging/msix/Assets'
New-Item -ItemType Directory -Force $outDir | Out-Null

# Canonical logo bars matching scripts/make-icons.ps1 (64x64 coordinate grid).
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

function Write-AssetPng {
    param(
        [Parameter(Mandatory)][string]$FileName,
        [Parameter(Mandatory)][int]$Width,
        [Parameter(Mandatory)][int]$Height,
        [double]$LogoFraction = 0.65,
        [bool]$TileBackground = $false,
        [bool]$FullBackground = $true
    )
    $visual = [System.Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()

    if ($FullBackground) {
        $bgBrush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.ColorConverter]::ConvertFromString($violet))
        $dc.DrawRectangle($bgBrush, $null, [System.Windows.Rect]::new(0, 0, $Width, $Height))
    }

    $logoSize = [math]::Min($Width, $Height) * $LogoFraction
    $ox = ($Width - $logoSize) / 2.0
    $oy = ($Height - $logoSize) / 2.0
    $scale = $logoSize / 64.0

    $dc.PushTransform([System.Windows.Media.TranslateTransform]::new($ox, $oy))
    $dc.PushTransform([System.Windows.Media.ScaleTransform]::new($scale, $scale))

    if ($TileBackground) {
        $tile = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.ColorConverter]::ConvertFromString($violet))
        $dc.DrawRoundedRectangle($tile, $null, [System.Windows.Rect]::new(0, 0, 64, 64), 17, 17)
    }

    $fgBrush = [System.Windows.Media.SolidColorBrush]::new([System.Windows.Media.Colors]::White)
    $penWidth = if ($logoSize -le 32) { $width * 1.35 } else { $width }
    $pen = [System.Windows.Media.Pen]::new($fgBrush, $penWidth)
    $pen.StartLineCap = $pen.EndLineCap = 'Round'
    foreach ($stroke in $strokes) {
        $dc.DrawGeometry($null, $pen, [System.Windows.Media.Geometry]::Parse($stroke))
    }

    $dc.Pop()
    $dc.Pop()
    $dc.Close()

    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($Width, $Height, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $path = Join-Path $outDir $FileName
    $fs = [System.IO.File]::Create($path)
    try { $encoder.Save($fs) } finally { $fs.Dispose() }
    "wrote $FileName (${Width}x${Height})"
}

Write-AssetPng -FileName 'StoreLogo.png' -Width 50 -Height 50 -LogoFraction 0.72
Write-AssetPng -FileName 'Square44x44Logo.png' -Width 44 -Height 44 -LogoFraction 0.72
Write-AssetPng -FileName 'Square44x44Logo.targetsize-24_altform-unplated.png' -Width 24 -Height 24 -LogoFraction 1.0 -TileBackground $true -FullBackground $false
Write-AssetPng -FileName 'Square71x71Logo.png' -Width 71 -Height 71 -LogoFraction 0.65
Write-AssetPng -FileName 'Square150x150Logo.png' -Width 150 -Height 150 -LogoFraction 0.56
Write-AssetPng -FileName 'Wide310x150Logo.png' -Width 310 -Height 150 -LogoFraction 0.56
Write-AssetPng -FileName 'Square310x310Logo.png' -Width 310 -Height 310 -LogoFraction 0.48
Write-AssetPng -FileName 'SplashScreen.png' -Width 620 -Height 300 -LogoFraction 0.42

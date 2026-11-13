# Run with Windows PowerShell 5.1. No extra packages are needed.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assets = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src/TurboSkimmer.App/Assets'))
$sizes = @(16, 20, 24, 32, 40, 48, 64, 256)
$source = [Drawing.Image]::FromFile((Join-Path $assets 'icon-source.png'))
# Thin source bowls disappear below 40 px. Draw these frames at their target resolution.
function Draw-SmallBadge([Drawing.Graphics]$graphics, [int]$size) {
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $inset = $size * 0.04
    $edge = $size - 2 * $inset
    $diameter = $size * 0.36
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $fill = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(59, 63, 216))
    $rim = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(105, 109, 240)), ([single]($size / 64.0))
    $font = New-Object Drawing.Font 'Segoe UI', ([single]($size * 0.83)), ([Drawing.FontStyle]::Bold), ([Drawing.GraphicsUnit]::Pixel)
    $letter = New-Object Drawing.Drawing2D.GraphicsPath
    $transform = New-Object Drawing.Drawing2D.Matrix
    try {
        $path.AddArc([single]$inset, [single]$inset, [single]$diameter, [single]$diameter, 180, 90)
        $path.AddArc([single]($inset + $edge - $diameter), [single]$inset, [single]$diameter, [single]$diameter, 270, 90)
        $path.AddArc([single]($inset + $edge - $diameter), [single]($inset + $edge - $diameter), [single]$diameter, [single]$diameter, 0, 90)
        $path.AddArc([single]$inset, [single]($inset + $edge - $diameter), [single]$diameter, [single]$diameter, 90, 90)
        $path.CloseFigure()
        $graphics.FillPath($fill, $path)
        $graphics.DrawPath($rim, $path)
        # Centre the ink bounds, independent of the font's line spacing and display DPI.
        $letter.AddString('B', $font.FontFamily, [int][Drawing.FontStyle]::Bold,
            $font.Size, [Drawing.PointF]::Empty, [Drawing.StringFormat]::GenericTypographic)
        $bounds = $letter.GetBounds()
        $transform.Translate([single](($size - $bounds.Width) / 2 - $bounds.X),
            [single](($size - $bounds.Height) / 2 - $bounds.Y))
        $letter.Transform($transform)
        $graphics.FillPath([Drawing.Brushes]::White, $letter)
    } finally {
        $transform.Dispose()
        $letter.Dispose()
        $font.Dispose()
        $rim.Dispose()
        $fill.Dispose()
        $path.Dispose()
    }
}
try {
    foreach ($disabled in @($false, $true)) {
        $frames = @()
        foreach ($size in $sizes) {
            $bitmap = New-Object Drawing.Bitmap $size, $size
            try {
                $graphics = [Drawing.Graphics]::FromImage($bitmap)
                try {
                    $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                    $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                    $graphics.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
                    if ($size -le 32) { Draw-SmallBadge $graphics $size }
                    else { $graphics.DrawImage($source, 0, 0, $size, $size) }
                } finally { $graphics.Dispose() }
                if ($disabled) {
                    for ($y = 0; $y -lt $size; $y++) {
                        for ($x = 0; $x -lt $size; $x++) {
                            $pixel = $bitmap.GetPixel($x, $y)
                            $grey = [int][Math]::Round(80 + 0.68 * (0.2126 * $pixel.R + 0.7152 * $pixel.G + 0.0722 * $pixel.B))
                            $bitmap.SetPixel($x, $y, [Drawing.Color]::FromArgb($pixel.A, $grey, $grey, $grey))
                        }
                    }
                }
                $stream = New-Object IO.MemoryStream
                try {
                    # DIB entries also work with the Windows PowerShell 5.1 icon decoder.
                    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Bmp)
                    $bmp = $stream.ToArray()
                    $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
                    $dib = New-Object byte[] (40 + $size * $size * 4 + $maskStride * $size)
                    [Array]::Copy($bmp, 14, $dib, 0, 40 + $size * $size * 4)
                    [Array]::Copy([BitConverter]::GetBytes([int]($size * 2)), 0, $dib, 8, 4)
                    for ($y = 0; $y -lt $size; $y++) {
                        for ($x = 0; $x -lt $size; $x++) {
                            if ($bitmap.GetPixel($x, $size - 1 - $y).A -eq 0) {
                                $index = 40 + $size * $size * 4 + $y * $maskStride + [int][Math]::Floor($x / 8)
                                $dib[$index] = $dib[$index] -bor (128 -shr ($x % 8))
                            }
                        }
                    }
                    $frames += ,$dib
                } finally { $stream.Dispose() }
            } finally { $bitmap.Dispose() }
        }
        $name = if ($disabled) { 'TurboSkimmer-disabled.ico' } else { 'TurboSkimmer.ico' }
        $file = [IO.File]::Create((Join-Path $assets $name))
        $writer = New-Object IO.BinaryWriter $file
        try {
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]$sizes.Count)
            $offset = 6 + 16 * $sizes.Count
            for ($i = 0; $i -lt $sizes.Count; $i++) {
                $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
                $writer.Write([byte]$dimension)
                $writer.Write([byte]$dimension)
                $writer.Write([uint16]0)
                $writer.Write([uint16]1)
                $writer.Write([uint16]32)
                $writer.Write([uint32]$frames[$i].Length)
                $writer.Write([uint32]$offset)
                $offset += $frames[$i].Length
            }
            foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
        } finally { $writer.Dispose() }
        Write-Output "Created $name ($($sizes -join ', ') px)"
    }
} finally { $source.Dispose() }

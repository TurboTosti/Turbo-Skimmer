# Run with Windows PowerShell 5.1. No extra packages are needed.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assets = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../src/TurboSkimmer.App/Assets'))
$sizes = @(16, 20, 24, 32, 40, 48, 64, 256)
$source = [Drawing.Image]::FromFile((Join-Path $assets 'icon-source.png'))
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
                    $graphics.DrawImage($source, 0, 0, $size, $size)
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

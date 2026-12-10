param(
    [string]$Output = (Join-Path (Split-Path -Parent $PSScriptRoot) 'app.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedPath([System.Drawing.RectangleF]$rect, [single]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [single]($size * 0.035)
    $rect = New-Object System.Drawing.RectangleF($pad, $pad, [single]($size - 2 * $pad), [single]($size - 2 * $pad))
    $radius = [single]($size * 0.21)
    $path = New-RoundedPath $rect $radius

    $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 26, 32, 45))
    $g.FillPath($bg, $path)
    $border = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 44, 53, 72), [Math]::Max(1, $size * 0.015))
    $g.DrawPath($border, $path)

    $cx = [single]($size * 0.40)
    $cy = [single]($size * 0.58)
    $rad = [single]($size * 0.21)
    $ring = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 76, 141, 255), [Math]::Max(1.6, $size * 0.075))
    $g.DrawEllipse($ring, $cx - $rad, $cy - $rad, $rad * 2, $rad * 2)

    $dot = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 76, 141, 255))
    $dotR = [single]($size * 0.055)
    $g.FillEllipse($dot, $cx - $dotR, $cy - $dotR, $dotR * 2, $dotR * 2)

    $amber = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 240, 160, 74), [Math]::Max(1.4, $size * 0.055))
    foreach ($factor in @(1.42, 1.82)) {
        $r = [single]($rad * $factor)
        $g.DrawArc($amber, $cx - $r, $cy - $r, $r * 2, $r * 2, 285, 65)
    }

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $ms.Dispose()
    $g.Dispose()
    $bmp.Dispose()
    return , $bytes
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) { $images += , (New-IconPng $size) }

$stream = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($stream)
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $data = $images[$i]
    $writer.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
    $writer.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]$data.Length)
    $writer.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $writer.Write($data) }
$writer.Flush()
[System.IO.File]::WriteAllBytes($Output, $stream.ToArray())
$writer.Dispose()
$stream.Dispose()
Write-Output ("icon written: {0} ({1} bytes)" -f $Output, (Get-Item $Output).Length)

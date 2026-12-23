param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\assets')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$assetDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
[System.IO.Directory]::CreateDirectory($assetDirectory) | Out-Null

function New-RoundedPath {
    param([float]$X, [float]$Y, [float]$Width, [float]$Height, [float]$Radius)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $Radius * 2
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc(($X + $Width - $d), $Y, $d, $d, 270, 90)
    $path.AddArc(($X + $Width - $d), ($Y + $Height - $d), $d, $d, 0, 90)
    $path.AddArc($X, ($Y + $Height - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-AppBitmap {
    param([int]$Size)
    $bitmap = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.ScaleTransform(($Size / 256.0), ($Size / 256.0))
    $background = New-RoundedPath 8 8 240 240 54
    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.Point(0, 0)),
        (New-Object System.Drawing.Point(256, 256)),
        ([System.Drawing.Color]::FromArgb(255, 21, 45, 72)),
        ([System.Drawing.Color]::FromArgb(255, 17, 82, 101)))
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 239, 247, 251))
    $dim = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 113, 155, 177))
    $aqua = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 45, 212, 191))
    $shadow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(28, 0, 0, 0))
    $graphics.FillPath($gradient, $background)
    $drawers = @(
        (New-RoundedPath 48 53 160 59 15),
        (New-RoundedPath 48 126 160 59 15)
    )
    foreach ($drawer in $drawers) { $graphics.FillPath($white, $drawer) }
    $graphics.FillEllipse($aqua, 65, 74, 17, 17)
    $graphics.FillEllipse($aqua, 65, 147, 17, 17)
    $slot1 = New-RoundedPath 127 77 58 10 5
    $slot2 = New-RoundedPath 127 150 58 10 5
    $graphics.FillPath($dim, $slot1)
    $graphics.FillPath($dim, $slot2)
    $graphics.FillEllipse($shadow, 140, 147, 91, 91)
    $graphics.FillEllipse($aqua, 144, 143, 84, 84)
    $checkPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 18, 56, 73), 10)
    $checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $checkPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $checkPoints = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(164, 184)),
        (New-Object System.Drawing.PointF(179, 198)),
        (New-Object System.Drawing.PointF(207, 169))
    )
    $graphics.DrawLines($checkPen, $checkPoints)
    $graphics.Dispose()
    foreach ($item in @($background, $gradient, $white, $dim, $aqua, $shadow, $slot1, $slot2, $checkPen) + $drawers) { $item.Dispose() }
    return $bitmap
}

$pngBitmap = New-AppBitmap 256
try { $pngBitmap.Save((Join-Path $assetDirectory 'app.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
finally { $pngBitmap.Dispose() }

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = New-Object 'System.Collections.Generic.List[byte[]]'
foreach ($size in $sizes) {
    $bitmap = New-AppBitmap $size
    $stream = New-Object System.IO.MemoryStream
    try {
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $images.Add($stream.ToArray())
    }
    finally { $stream.Dispose(); $bitmap.Dispose() }
}

$fileStream = [System.IO.File]::Create((Join-Path $assetDirectory 'app.ico'))
$writer = New-Object System.IO.BinaryWriter($fileStream)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($index = 0; $index -lt $sizes.Count; $index++) {
        $dimension = if ($sizes[$index] -eq 256) { 0 } else { $sizes[$index] }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$index].Length)
        $writer.Write([uint32]$offset)
        $offset += $images[$index].Length
    }
    foreach ($bytes in $images) { $writer.Write($bytes) }
}
finally { $writer.Dispose(); $fileStream.Dispose() }

Write-Output (Join-Path $assetDirectory 'app.ico')

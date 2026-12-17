param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-IconPng {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        # Dark rounded tile with a teal workshop tint.
        $rect = New-Object System.Drawing.RectangleF(0, 0, $Size, $Size)
        $radius = [float]($Size * 0.22)
        $d = $radius * 2
        $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
        $tile.AddArc(0, 0, $d, $d, 180, 90)
        $tile.AddArc($Size - $d, 0, $d, $d, 270, 90)
        $tile.AddArc($Size - $d, $Size - $d, $d, $d, 0, 90)
        $tile.AddArc(0, $Size - $d, $d, $d, 90, 90)
        $tile.CloseFigure()

        $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $rect,
            [System.Drawing.Color]::FromArgb(255, 9, 12, 14),
            [System.Drawing.Color]::FromArgb(255, 19, 48, 42),
            45)
        $g.FillPath($fill, $tile)
        $fill.Dispose()

        $edge = New-Object System.Drawing.Pen(
            [System.Drawing.Color]::FromArgb(190, 53, 126, 108),
            [float]([Math]::Max(1, $Size * 0.017)))
        $g.DrawPath($edge, $tile)
        $edge.Dispose()
        $tile.Dispose()

        # The "N" mark used in the app's sidebar.
        $stroke = [float]([Math]::Max(1.6, $Size * 0.082))
        $mark = New-Object System.Drawing.Pen(
            [System.Drawing.Color]::FromArgb(255, 89, 226, 189),
            $stroke)
        $mark.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $mark.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $mark.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $line = @(
            (New-Object System.Drawing.PointF([float]($Size * 0.31), [float]($Size * 0.71))),
            (New-Object System.Drawing.PointF([float]($Size * 0.31), [float]($Size * 0.29))),
            (New-Object System.Drawing.PointF([float]($Size * 0.69), [float]($Size * 0.71))),
            (New-Object System.Drawing.PointF([float]($Size * 0.69), [float]($Size * 0.29)))
        )
        $g.DrawLines($mark, $line)
        $mark.Dispose()

        # Amber status dot.
        $dot = [float]([Math]::Max(1.8, $Size * 0.052))
        $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 245, 189, 88))
        $g.FillEllipse($dotBrush, [float]($Size * 0.75), [float]($Size * 0.15), $dot, $dot)
        $dotBrush.Dispose()

        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bytes = $ms.ToArray()
        $ms.Dispose()
        return ,$bytes
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) {
    $images += ,(New-IconPng -Size $size)
}

$dir = [System.IO.Path]::GetDirectoryName($OutputPath)
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }

$fs = [System.IO.File]::Create($OutputPath)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$sizes.Count)

    $offset = 6 + (16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $size = $sizes[$i]
        $bytes = [byte[]]$images[$i]
        $dim = if ($size -ge 256) { 0 } else { $size }
        $bw.Write([byte]$dim)
        $bw.Write([byte]$dim)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]$bytes.Length)
        $bw.Write([uint32]$offset)
        $offset += $bytes.Length
    }

    foreach ($image in $images) {
        $bw.Write([byte[]]$image)
    }
}
finally {
    $bw.Dispose()
    $fs.Dispose()
}

Write-Host "Icon written to $OutputPath"

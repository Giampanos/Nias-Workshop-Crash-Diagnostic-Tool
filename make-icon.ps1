param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath,
    [string]$SourcePath = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if (-not $SourcePath) { $SourcePath = Join-Path $PSScriptRoot 'brand-mark.png' }
if (-not (Test-Path -LiteralPath $SourcePath)) {
    throw "Icon source image was not found: $SourcePath"
}
$source = [System.Drawing.Image]::FromFile($SourcePath)

function New-IconDib {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.DrawImage($source, 0, 0, $Size, $Size)
    }
    finally {
        $g.Dispose()
    }

    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    try {
        $bw.Write([uint32]40)
        $bw.Write([int32]$Size)
        $bw.Write([int32]($Size * 2))
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]0)
        $bw.Write([uint32]($Size * $Size * 4))
        $bw.Write([int32]0)
        $bw.Write([int32]0)
        $bw.Write([uint32]0)
        $bw.Write([uint32]0)

        $rect = New-Object System.Drawing.Rectangle(0, 0, $Size, $Size)
        $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $row = New-Object byte[] ($Size * 4)
            for ($y = $Size - 1; $y -ge 0; $y--) {
                $ptr = [IntPtr]($data.Scan0.ToInt64() + ($y * $data.Stride))
                [System.Runtime.InteropServices.Marshal]::Copy($ptr, $row, 0, $row.Length)
                $bw.Write($row)
            }
        }
        finally {
            $bmp.UnlockBits($data)
        }

        $maskRowSize = [int]([Math]::Floor(($Size + 31) / 32) * 4)
        $maskRow = New-Object byte[] $maskRowSize
        for ($y = 0; $y -lt $Size; $y++) {
            $bw.Write($maskRow)
        }
        $bw.Flush()
        $bytes = $ms.ToArray()
        return ,$bytes
    }
    finally {
        $bw.Dispose()
        $ms.Dispose()
        $bmp.Dispose()
    }
}

try {
    $sizes = @(16, 24, 32, 48, 64, 128, 256)
    $images = @()
    foreach ($size in $sizes) {
        $images += ,(New-IconDib -Size $size)
    }
}
finally {
    $source.Dispose()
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

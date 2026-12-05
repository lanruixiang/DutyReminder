# 生成程序图标与默认提示音（无需外部素材）
# 用法: powershell -ExecutionPolicy Bypass -File scripts\generate-assets.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root "src\DutyReminder.App\Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

Add-Type -AssemblyName System.Drawing

function New-RoundedPath([int]$size, [int]$radius) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = $radius * 2
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($size - $d - 1, 0, $d, $d, 270, 90)
    $path.AddArc($size - $d - 1, $size - $d - 1, $d, $d, 0, 90)
    $path.AddArc(0, $size - $d - 1, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap([int]$size) {
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $rect = [System.Drawing.Rectangle]::new(0, 0, $size, $size)
    $radius = [int]($size * 0.22)
    $path = New-RoundedPath $size $radius
    $c1 = [System.Drawing.Color]::FromArgb(255, 59, 130, 246)
    $c2 = [System.Drawing.Color]::FromArgb(255, 37, 99, 235)
    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, $c1, $c2, 45.0)
    $g.FillPath($brush, $path)

    $penWidth = [single]($size * 0.085)
    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, $penWidth)
    $pen.SetLineCap([System.Drawing.Drawing2D.LineCap]::Round, [System.Drawing.Drawing2D.LineCap]::Round, [System.Drawing.Drawing2D.DashCap]::Flat)
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    [System.Drawing.PointF[]]$pts = @(
        [System.Drawing.PointF]::new([single]($size * 0.26), [single]($size * 0.52)),
        [System.Drawing.PointF]::new([single]($size * 0.43), [single]($size * 0.69)),
        [System.Drawing.PointF]::new([single]($size * 0.75), [single]($size * 0.32))
    )
    $g.DrawLines($pen, $pts)

    $g.Dispose()
    $pen.Dispose()
    $brush.Dispose()
    $path.Dispose()
    return ,$bmp
}

# 使用经典 32 位 DIB 图标格式，兼容性最好
function New-IconDib([System.Drawing.Bitmap]$bmp) {
    $size = $bmp.Width
    $rect = [System.Drawing.Rectangle]::new(0, 0, $size, $size)
    $lock = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $lock.Stride
    $buffer = [byte[]]::new($stride * $size)
    [System.Runtime.InteropServices.Marshal]::Copy($lock.Scan0, $buffer, 0, $buffer.Length)
    $bmp.UnlockBits($lock)
    $bmp.Dispose()

    $ms = [System.IO.MemoryStream]::new()
    $bw = [System.IO.BinaryWriter]::new($ms)
    $bw.Write([UInt32]40)
    $bw.Write([Int32]$size)
    $bw.Write([Int32]($size * 2))
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]0)
    $bw.Write([UInt32]($size * $size * 4))
    $bw.Write([Int32]0)
    $bw.Write([Int32]0)
    $bw.Write([UInt32]0)
    $bw.Write([UInt32]0)

    for ($y = $size - 1; $y -ge 0; $y--) {
        $bw.Write($buffer, $y * $stride, $size * 4)
    }

    $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
    $mask = [byte[]]::new($maskStride * $size)
    $bw.Write($mask)

    $bw.Flush()
    return ,$ms.ToArray()
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $images += ,(New-IconDib $bmp)
}

$icoPath = Join-Path $assets "app.ico"
$fs = [System.IO.File]::Open($icoPath, [System.IO.FileMode]::Create)
$bw = [System.IO.BinaryWriter]::new($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $images[$i]
    $dim = $s
    if ($s -ge 256) { $dim = 0 }
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $bw.Write($data) }
$bw.Flush()
$bw.Dispose()
$fs.Dispose()
Write-Host "已生成图标: $icoPath"

# ---------- 默认提示音（柔和双音铃声） ----------
$sampleRate = 44100
$duration = 1.1
$total = [int]($sampleRate * $duration)
$ms = [System.IO.MemoryStream]::new()
$bw = [System.IO.BinaryWriter]::new($ms)
$dataLength = $total * 2

$bw.Write([char[]]"RIFF")
$bw.Write([UInt32](36 + $dataLength))
$bw.Write([char[]]"WAVE")
$bw.Write([char[]]"fmt ")
$bw.Write([UInt32]16)
$bw.Write([UInt16]1)
$bw.Write([UInt16]1)
$bw.Write([UInt32]$sampleRate)
$bw.Write([UInt32]($sampleRate * 2))
$bw.Write([UInt16]2)
$bw.Write([UInt16]16)
$bw.Write([char[]]"data")
$bw.Write([UInt32]$dataLength)

for ($i = 0; $i -lt $total; $i++) {
    $t = $i / $sampleRate
    $v = 0.0
    $v += 0.55 * [Math]::Sin(2 * [Math]::PI * 1318.5 * $t) * [Math]::Exp(-14 * $t)
    if ($t -gt 0.20) {
        $t2 = $t - 0.20
        $v += 0.75 * [Math]::Sin(2 * [Math]::PI * 880.0 * $t2) * [Math]::Exp(-3.6 * $t2)
    }
    $v = $v * 0.7
    if ($v -gt 1) { $v = 1 }
    if ($v -lt -1) { $v = -1 }
    $bw.Write([Int16]($v * 30000))
}

$wavPath = Join-Path $assets "default.wav"
$bw.Flush()
[System.IO.File]::WriteAllBytes($wavPath, $ms.ToArray())
$bw.Dispose()
$ms.Dispose()
Write-Host "已生成提示音: $wavPath"

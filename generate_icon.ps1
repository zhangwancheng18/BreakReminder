# Generates a crisp multi-resolution app.ico (16, 32, 48, 256) for BreakReminder
param(
    [string]$OutPath = "$PSScriptRoot\assets\app.ico"
)

Add-Type -AssemblyName System.Drawing

$outDir = Split-Path -Parent $OutPath
if (!(Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

function New-IconPngBytes([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]($size * 0.06)
    $diam = [float]($size - $pad * 2)

    # Rounded circular Indigo -> Cyan gradient background
    $rect = New-Object System.Drawing.RectangleF($pad, $pad, $diam, $diam)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 99, 102, 241),
        [System.Drawing.Color]::FromArgb(255, 56, 189, 248),
        45.0
    )
    $g.FillEllipse($grad, $rect)

    # Subtle inner light ring
    $ringPenW = [float]([Math]::Max(1.2, $size * 0.075))
    $ringPad = [float]($size * 0.21)
    $ringDiam = [float]($size - $ringPad * 2.0)
    $ringRect = New-Object System.Drawing.RectangleF($ringPad, $ringPad, $ringDiam, $ringDiam)
    $trackPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 255, 255, 255), $ringPenW)
    $g.DrawEllipse($trackPen, $ringRect)

    # Active progress arc (270 degrees)
    $arcPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $ringPenW)
    $arcPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arcPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($arcPen, $ringRect, [float]-90, [float]255)

    # Stylized leaf / clock-hand center dot
    $cx = [float]($size / 2.0)
    $cy = [float]($size / 2.0)
    $handW = [float]([Math]::Max(1.2, $size * 0.065))
    $handPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $handW)
    $handPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $handPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($handPen, $cx, $cy, $cx, [float]($cy - $size * 0.16))
    $g.DrawLine($handPen, $cx, $cy, [float]($cx + $size * 0.12), [float]($cy + $size * 0.07))

    $dotR = [float]([Math]::Max(1.4, $size * 0.055))
    $g.FillEllipse([System.Drawing.Brushes]::White, [float]($cx - $dotR), [float]($cy - $dotR), [float]($dotR * 2.0), [float]($dotR * 2.0))

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()

    $ms.Dispose()
    $handPen.Dispose()
    $arcPen.Dispose()
    $trackPen.Dispose()
    $grad.Dispose()
    $g.Dispose()
    $bmp.Dispose()

    return ,$bytes
}

$sizes = @(16, 32, 48, 256)
$images = @()
foreach ($s in $sizes) {
    $images += ,@($s, (New-IconPngBytes $s))
}

$fs = [System.IO.File]::Create($OutPath)
$bw = New-Object System.IO.BinaryWriter($fs)

# ICO Header
$bw.Write([UInt16]0)             # Reserved
$bw.Write([UInt16]1)             # Type = 1 (ICO)
$bw.Write([UInt16]$images.Count) # Image count

$offset = 6 + 16 * $images.Count
foreach ($entry in $images) {
    $sz = $entry[0]
    $data = $entry[1]
    $bSz = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($bSz)              # Width
    $bw.Write($bSz)              # Height
    $bw.Write([byte]0)           # Palette
    $bw.Write([byte]0)           # Reserved
    $bw.Write([UInt16]1)         # Color planes
    $bw.Write([UInt16]32)        # Bits per pixel
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}

foreach ($entry in $images) {
    $bw.Write([byte[]]$entry[1])
}

$bw.Flush()
$bw.Dispose()
$fs.Dispose()

Write-Output "Generated icon: $OutPath ($((Get-Item $OutPath).Length) bytes)"

# Draws Buffet's icons (a serving cloche on a plate) and writes them to src/Buffet/Assets as .ico files.
# Run from anywhere: pwsh tools/make-icons.ps1

Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\Buffet\Assets'
New-Item -ItemType Directory -Force $out, (Join-Path $PSScriptRoot '..\docs') | Out-Null

# Draws the cloche into graphics $g inside the square ($x, $y, $s).
# $Badge adds a dot at the top right (used for the "updates waiting" tray icon).
function Draw-Cloche {
    param($g, [double]$x, [double]$y, [double]$s, [System.Drawing.Color]$Color, [bool]$Badge)

    $brush = New-Object System.Drawing.SolidBrush $Color
    $cx = $x + $s * 0.5

    # Plate: a flat bar under the dome
    $plateTop = $y + $s * 0.74
    $plateH = [Math]::Max(1.5, $s * 0.085)
    $g.FillRectangle($brush, [float]($x + $s * 0.06), [float]$plateTop, [float]($s * 0.88), [float]$plateH)

    # Dome: the top half of an ellipse, lifted off the plate by a hairline gap
    $gap = [Math]::Max(1.0, $s * 0.05)
    $rx = $s * 0.38; $ry = $s * 0.40
    $base = $plateTop - $gap
    $g.FillPie($brush, [float]($cx - $rx), [float]($base - $ry), [float]($rx * 2), [float]($ry * 2), 180, 180)

    # Handle on top
    $kr = [Math]::Max(1.0, $s * 0.065)
    $g.FillEllipse($brush, [float]($cx - $kr), [float]($base - $ry - $kr * 1.5), [float]($kr * 2), [float]($kr * 2))

    $old = $g.CompositingMode
    $g.CompositingMode = 'SourceCopy'
    $clear = [System.Drawing.Color]::FromArgb(0, 0, 0, 0)

    # A reflection on the dome, cut back to transparent. Only where there are enough pixels to show it.
    if ($s -ge 30) {
        $pen = New-Object System.Drawing.Pen $clear, ([float]($s * 0.045))
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $g.DrawArc($pen, [float]($cx - $rx * 0.66), [float]($base - $ry * 0.66), [float]($rx * 1.32), [float]($ry * 1.32), 200, 42)
    }

    if ($Badge) {
        $br = $s * 0.17
        $bx = $x + $s * 0.83; $by = $y + $s * 0.19
        $ring = $br + [Math]::Max(1.0, $s * 0.07)
        $g.FillEllipse((New-Object System.Drawing.SolidBrush $clear), [float]($bx - $ring), [float]($by - $ring), [float]($ring * 2), [float]($ring * 2))
        $g.CompositingMode = $old
        $g.FillEllipse($brush, [float]($bx - $br), [float]($by - $br), [float]($br * 2), [float]($br * 2))
    }
    $g.CompositingMode = $old
}

function New-Canvas([int]$Size) {
    $bmp = New-Object System.Drawing.Bitmap $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    return $bmp, $g
}

function New-TrayBitmap([int]$Size, [System.Drawing.Color]$Color, [bool]$Badge) {
    $bmp, $g = New-Canvas $Size
    Draw-Cloche $g 0 0 $Size $Color $Badge
    $g.Dispose(); return $bmp
}

function New-AppBitmap([int]$Size) {
    $bmp, $g = New-Canvas $Size
    $s = [double]$Size
    $inset = [Math]::Max(0.5, $s * 0.03)
    $rad = $s * 0.23
    $w = $s - 2 * $inset
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc([float]$inset, [float]$inset, [float]$rad, [float]$rad, 180, 90)
    $path.AddArc([float]($inset + $w - $rad), [float]$inset, [float]$rad, [float]$rad, 270, 90)
    $path.AddArc([float]($inset + $w - $rad), [float]($inset + $w - $rad), [float]$rad, [float]$rad, 0, 90)
    $path.AddArc([float]$inset, [float]($inset + $w - $rad), [float]$rad, [float]$rad, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 14, 14, 14))), $path)
    # Hairline edge so the tile still reads on a black taskbar
    $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 58, 58, 58)), ([float][Math]::Max(1, $s / 128))), $path)
    # White cloche on its own layer so the cuts show the tile through
    $glyph, $gg = New-Canvas $Size
    Draw-Cloche $gg ($s * 0.16) ($s * 0.15) ($s * 0.68) ([System.Drawing.Color]::FromArgb(255, 245, 245, 245)) $false
    $gg.Dispose()
    $g.DrawImage($glyph, 0, 0)
    $g.Dispose(); return $bmp
}

function Write-Ico([string]$Path, [System.Drawing.Bitmap[]]$Images) {
    $pngs = foreach ($img in $Images) {
        $ms = New-Object System.IO.MemoryStream
        $img.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        , $ms.ToArray()
    }
    $fs = [System.IO.File]::Create($Path)
    $w = New-Object System.IO.BinaryWriter $fs
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$Images.Count)
    $offset = 6 + 16 * $Images.Count
    for ($i = 0; $i -lt $Images.Count; $i++) {
        $dim = $Images[$i].Width
        $b = if ($dim -ge 256) { 0 } else { $dim }
        $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
        $offset += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $w.Write([byte[]]$p) }
    $w.Close()
}

$white = [System.Drawing.Color]::FromArgb(255, 255, 255, 255)
$black = [System.Drawing.Color]::FromArgb(255, 18, 18, 18)

$traySizes = 16, 20, 24, 32, 40, 48
foreach ($variant in @(@{ Name = 'white'; Color = $white }, @{ Name = 'black'; Color = $black })) {
    Write-Ico (Join-Path $out "tray-$($variant.Name).ico") ($traySizes | % { New-TrayBitmap $_ $variant.Color $false })
    Write-Ico (Join-Path $out "tray-$($variant.Name)-update.ico") ($traySizes | % { New-TrayBitmap $_ $variant.Color $true })
}

Write-Ico (Join-Path $out 'buffet.ico') (16, 24, 32, 48, 64, 128, 256 | % { New-AppBitmap $_ })
(New-AppBitmap 256).Save((Join-Path $PSScriptRoot '..\docs\icon.png'))

# Contact sheet for checking the small sizes by eye (dark taskbar left, light taskbar right).
$sheet = New-Object System.Drawing.Bitmap 360, 120
$sg = [System.Drawing.Graphics]::FromImage($sheet)
$sg.Clear([System.Drawing.Color]::FromArgb(255, 32, 32, 32))
$sg.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 238, 238, 238))), 180, 0, 180, 120)
$px = 10
foreach ($sz in 16, 24, 32) {
    $sg.DrawImage((New-TrayBitmap $sz $white $false), $px, 10)
    $sg.DrawImage((New-TrayBitmap $sz $white $true), $px, 60)
    $sg.DrawImage((New-TrayBitmap $sz $black $false), $px + 180, 10)
    $sg.DrawImage((New-TrayBitmap $sz $black $true), $px + 180, 60)
    $px += $sz + 14
}
$sg.DrawImage((New-AppBitmap 48), 120, 60)
$sheet.Save((Join-Path $env:TEMP 'buffet-icon-sheet.png'))

Get-ChildItem $out -File | Select-Object Name, Length

# Draws the Add-in Manager icon (Grasshopper-green rounded square with a white on/off switch)
# and writes:
#   src\AddinManager.Revit\Resources\icon16.png, icon32.png   ribbon button
#   src\AddinManager\App\AppIcon.ico                          desktop app (16 to 256 px, PNG frames)
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-icons.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconPng([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    # Grasshopper green: the fill of a selected component on the canvas (GH_Skin.palette_normal_selected).
    $ink = [System.Drawing.Color]::FromArgb(255, 0x82, 0xD7, 0x32)

    # Card: the whole square at small sizes, a little margin at large ones.
    $m = if ($s -ge 48) { [single]($s * 0.04) } else { [single]0 }
    $card = New-RoundedRect $m $m ($s - 2 * $m) ($s - 2 * $m) ([single]($s * 0.22))
    $g.FillPath((New-Object System.Drawing.SolidBrush $ink), $card)

    # Switch: white pill, green knob on the right (= on).
    $w = [single]($s * 0.66); $h = [single]($s * 0.36)
    $x = [single](($s - $w) / 2); $y = [single](($s - $h) / 2)
    $pill = New-RoundedRect $x $y $w $h ([single]($h / 2))
    $g.FillPath([System.Drawing.Brushes]::White, $pill)
    $inset = [single][Math]::Max(1.2, $s * 0.06)
    $d = $h - 2 * $inset
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $ink), [single]($x + $w - $inset - $d), [single]($y + $inset), $d, $d)

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

# Ribbon
$res = Join-Path $root 'src\AddinManager.Revit\Resources'
New-Item -ItemType Directory -Force $res | Out-Null
[IO.File]::WriteAllBytes((Join-Path $res 'icon16.png'), (New-IconPng 16))
[IO.File]::WriteAllBytes((Join-Path $res 'icon32.png'), (New-IconPng 32))

# .ico with PNG frames (Windows Vista and later read them)
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = @($sizes | ForEach-Object { , (New-IconPng $_) })
$ico = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $ico
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $b = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$frames[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $bw.Write($f) }
$bw.Flush()
$icoPath = Join-Path $root 'src\AddinManager\App\AppIcon.ico'
[IO.File]::WriteAllBytes($icoPath, $ico.ToArray())
Write-Host "icons written: $res, $icoPath"

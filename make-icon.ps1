# Génère src\app.ico et src\icon256.png (la maison à outils : toit et cheminée blancs, fenêtres aux couleurs des modules, porte, sur fond violet) — à lancer avant build.ps1 quand le logo change
Add-Type -AssemblyName System.Drawing
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$sizes = 16, 24, 32, 48, 64, 128, 256
function RoundRect($x, $y, $w, $h, $r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}
function Brush($hex) { New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($hex)) }
$pngs = foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $k = $s / 100.0
    # fond violet
    $g.FillPath((Brush '#5B4FE8'), (RoundRect 0 0 ($s - 0.01) ($s - 0.01) (24 * $k)))
    $white = Brush '#FFFFFF'
    # cheminée puis toit (coins arrondis : contour épais à jointures rondes)
    $g.FillPath($white, (RoundRect (64 * $k) (18 * $k) (9 * $k) (18 * $k) (2 * $k)))
    $roof = New-Object System.Drawing.Drawing2D.GraphicsPath
    $roof.AddPolygon([System.Drawing.PointF[]]@((New-Object System.Drawing.PointF (50 * $k), (17 * $k)), (New-Object System.Drawing.PointF (82 * $k), (42 * $k)), (New-Object System.Drawing.PointF (18 * $k), (42 * $k))))
    $g.FillPath($white, $roof)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), (6 * $k)
    $pen.LineJoin = 'Round'
    $g.DrawPath($pen, $roof)
    # trois fenêtres aux couleurs des modules, et la porte
    $g.FillPath((Brush '#60A5FA'), (RoundRect (22 * $k) (49 * $k) (26 * $k) (14 * $k) (4 * $k)))
    $g.FillPath((Brush '#FBBF24'), (RoundRect (52 * $k) (49 * $k) (26 * $k) (14 * $k) (4 * $k)))
    $g.FillPath((Brush '#34D399'), (RoundRect (22 * $k) (67 * $k) (26 * $k) (15 * $k) (4 * $k)))
    $door = New-Object System.Drawing.Drawing2D.GraphicsPath
    $door.AddLine((54 * $k), (82 * $k), (54 * $k), (73 * $k))
    $door.AddArc((54 * $k), (62 * $k), (22 * $k), (22 * $k), 180, 180)
    $door.AddLine((76 * $k), (73 * $k), (76 * $k), (82 * $k))
    $door.CloseFigure()
    $g.FillPath((Brush '#F87171'), $door)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    , $ms.ToArray()
}
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256)); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$len); $w.Write([UInt32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $w.Write($p) }
[System.IO.File]::WriteAllBytes((Join-Path $here 'src\app.ico'), $out.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path $here 'src\icon256.png'), $pngs[-1])

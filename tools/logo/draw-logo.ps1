# Draws modicon.png (480x480) with System.Drawing. Run: powershell -ExecutionPolicy Bypass -File tools/logo/draw-logo.ps1 -Out modicon.png
param([string]$Out)
Add-Type -AssemblyName System.Drawing
$S = 480
$bmp = New-Object System.Drawing.Bitmap $S, $S, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
$g.Clear([System.Drawing.Color]::Transparent)
function C($h, $a = 255) { $c = [System.Drawing.ColorTranslator]::FromHtml($h); [System.Drawing.Color]::FromArgb($a, $c.R, $c.G, $c.B) }
function P([float]$x, [float]$y) { New-Object System.Drawing.PointF $x, $y }

# Rounded tile clip
$r = 64; $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
$tile.AddArc(8, 8, 2*$r, 2*$r, 180, 90); $tile.AddArc($S-8-2*$r, 8, 2*$r, 2*$r, 270, 90)
$tile.AddArc($S-8-2*$r, $S-8-2*$r, 2*$r, 2*$r, 0, 90); $tile.AddArc(8, $S-8-2*$r, 2*$r, 2*$r, 90, 90); $tile.CloseFigure()
$g.SetClip($tile)

# Land: warm meadow gradient
$land = New-Object System.Drawing.Drawing2D.LinearGradientBrush (P 0 0), (P 0 $S), (C '#9cc46a'), (C '#5f9443')
$g.FillRectangle($land, 0, 0, $S, $S)

# Distant hills at the top
$h1 = New-Object System.Drawing.Drawing2D.GraphicsPath
$h1.AddBeziers([System.Drawing.PointF[]]@((P 0 150), (P 70 70), (P 150 60), (P 215 120), (P 270 60), (P 360 40), (P 480 130)))
$h1.AddLine((P 480 130), (P 480 0)); $h1.AddLine((P 480 0), (P 0 0)); $h1.CloseFigure()
$g.FillPath((New-Object System.Drawing.Drawing2D.LinearGradientBrush (P 0 30), (P 0 150), (C '#3f6b4a'), (C '#5b8a4e')), $h1)
$h2 = New-Object System.Drawing.Drawing2D.GraphicsPath
$h2.AddBeziers([System.Drawing.PointF[]]@((P 0 95), (P 60 40), (P 120 30), (P 180 75), (P 260 15), (P 380 5), (P 480 55)))
$h2.AddLine((P 480 55), (P 480 0)); $h2.AddLine((P 480 0), (P 0 0)); $h2.CloseFigure()
$g.FillPath((New-Object System.Drawing.SolidBrush (C '#2f5240')), $h2)
# Sky band behind hills
$sky = New-Object System.Drawing.Drawing2D.GraphicsPath
$sky.AddBeziers([System.Drawing.PointF[]]@((P 0 60), (P 50 20), (P 110 12), (P 170 45), (P 230 5), (P 320 0), (P 480 40)))
$sky.AddLine((P 480 40), (P 480 0)); $sky.AddLine((P 480 0), (P 0 0)); $sky.CloseFigure()
$g.FillPath((New-Object System.Drawing.Drawing2D.LinearGradientBrush (P 0 0), (P 0 60), (C '#f3d9a4'), (C '#e9b97a')), $sky)

# Sea at the bottom, with a sandy shore
$shore = New-Object System.Drawing.Drawing2D.GraphicsPath
$shore.AddBeziers([System.Drawing.PointF[]]@((P 0 372), (P 110 344), (P 210 352), (P 300 340), (P 380 330), (P 440 338), (P 480 326)))
$shore.AddLine((P 480 326), (P 480 480)); $shore.AddLine((P 480 480), (P 0 480)); $shore.CloseFigure()
$g.FillPath((New-Object System.Drawing.SolidBrush (C '#e8d49a')), $shore)
$sea = New-Object System.Drawing.Drawing2D.GraphicsPath
$sea.AddBeziers([System.Drawing.PointF[]]@((P 0 392), (P 110 366), (P 210 374), (P 300 362), (P 380 352), (P 440 360), (P 480 348)))
$sea.AddLine((P 480 348), (P 480 480)); $sea.AddLine((P 480 480), (P 0 480)); $sea.CloseFigure()

# River pens (water body + light core)
function RiverPen([float]$w) { $p = New-Object System.Drawing.Pen (C '#2f86c4'), $w; $p.StartCap = 'Round'; $p.EndCap = 'Round'; $p.LineJoin = 'Round'; $p }
function CorePen([float]$w) { $p = New-Object System.Drawing.Pen (C '#9fd8f5'), $w; $p.StartCap = 'Round'; $p.EndCap = 'Round'; $p.LineJoin = 'Round'; $p }
function BankPen([float]$w) { $p = New-Object System.Drawing.Pen (C '#e8d49a'), $w; $p.StartCap = 'Round'; $p.EndCap = 'Round'; $p.LineJoin = 'Round'; $p }

# Main stem from the hills down to the delta apex (~ 250, 290)
$stem = [System.Drawing.PointF[]]@((P 238 52), (P 196 120), (P 300 165), (P 290 205), (P 280 245), (P 215 250), (P 245 292))
# Tributary joining from the right
$trib = [System.Drawing.PointF[]]@((P 440 70), (P 390 140), (P 330 150), (P 298 188))
# Delta distributaries from the apex to the sea
$d1 = [System.Drawing.PointF[]]@((P 245 292), (P 222 325), (P 175 345), (P 140 410))
$d2 = [System.Drawing.PointF[]]@((P 245 292), (P 252 330), (P 232 360), (P 248 405))
$d3 = [System.Drawing.PointF[]]@((P 245 292), (P 278 318), (P 322 332), (P 350 398))
$d4 = [System.Drawing.PointF[]]@((P 245 292), (P 268 302), (P 330 302), (P 430 385))

# Oxbow lake: a cut-off crescent beside the big bend on the left
$ox = New-Object System.Drawing.Drawing2D.GraphicsPath
$ox.AddArc(142, 196, 74, 74, 100, 250)

# The stem widens downstream: upper half narrow, lower half wide
$stemA = [System.Drawing.PointF[]]@($stem[0], $stem[1], $stem[2], $stem[3])
$stemB = [System.Drawing.PointF[]]@($stem[3], $stem[4], $stem[5], $stem[6])

# Banks first (sand halo), then water, then light core
foreach ($b in @(@($stemA, 26), @($stemB, 38), @($trib, 20), @($d1, 20), @($d2, 18), @($d3, 20), @($d4, 16))) { $g.DrawBeziers((BankPen $b[1]), $b[0]) }
$g.DrawPath((BankPen 24), $ox)
$g.DrawBeziers((RiverPen 17), $stemA); $g.DrawBeziers((RiverPen 27), $stemB); $g.DrawBeziers((RiverPen 13), $trib)
foreach ($b in @(@($d1, 13), @($d2, 11), @($d3, 13), @($d4, 10))) { $g.DrawBeziers((RiverPen $b[1]), $b[0]) }
$g.DrawPath((RiverPen 15), $ox)
$g.DrawBeziers((CorePen 5), $stemA); $g.DrawBeziers((CorePen 8), $stemB); $g.DrawBeziers((CorePen 3.5), $trib)
foreach ($b in @($d1, $d3)) { $g.DrawBeziers((CorePen 3.5), $b) }
$g.DrawPath((CorePen 4.5), $ox)

# Sea over the channel ends, so the mouths open into it
$g.FillPath((New-Object System.Drawing.Drawing2D.LinearGradientBrush (P 0 345), (P 0 480), (C '#3c9dd0'), (C '#1d5f93')), $sea)

# Reeds around the delta (small strokes) and a few trees on the meadow
$reed = New-Object System.Drawing.Pen (C '#3f6e33'), 3; $reed.StartCap = 'Round'; $reed.EndCap = 'Round'
foreach ($pt in @(@(198,318), @(206,312), @(290,334), @(298,328), @(372,336), @(120,356), @(128,350), @(214,355))) {
  $x = $pt[0]; $y = $pt[1]
  $g.DrawLine($reed, $x, $y, $x - 3, $y - 14); $g.DrawLine($reed, $x + 4, $y, $x + 6, $y - 12); $g.DrawLine($reed, $x + 8, $y, $x + 7, $y - 9)
}
$tree = New-Object System.Drawing.SolidBrush (C '#2f5d34'); $trunk = New-Object System.Drawing.SolidBrush (C '#5a3f2a')
foreach ($pt in @(@(80, 230, 30), @(110, 290, 24), @(380, 230, 28), @(415, 262, 22), @(60, 300, 20), @(350, 270, 18))) {
  $x = $pt[0]; $y = $pt[1]; $s = $pt[2]
  $g.FillRectangle($trunk, $x - 2, $y, 4, $s * 0.45)
  $g.FillEllipse($tree, $x - $s / 2, $y - $s * 0.75, $s, $s)
}

# Sea glints
$glint = New-Object System.Drawing.Pen (C '#cfeefc' 200), 3; $glint.StartCap = 'Round'; $glint.EndCap = 'Round'
$g.DrawLine($glint, 60, 420, 100, 418); $g.DrawLine($glint, 300, 430, 350, 428); $g.DrawLine($glint, 180, 452, 215, 451); $g.DrawLine($glint, 400, 405, 432, 404)

# Tile edge: inner highlight and dark rim
$g.ResetClip()
$g.DrawPath((New-Object System.Drawing.Pen (C '#ffffff' 70), 6), $tile)
$g.DrawPath((New-Object System.Drawing.Pen (C '#1f3a2c'), 8), $tile)

$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"saved $Out"

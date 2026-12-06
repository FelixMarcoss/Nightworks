# Gera Assets\logo.png e app.ico: cubo (Unity) + interruptor (menu/mod) sobre fundo indigo->violeta.
# Uso: powershell -File Assets\make_icon.ps1
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot
$S = 1024

function RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); return $p
}
function C($hex, $a = 255) { $c = [System.Drawing.ColorTranslator]::FromHtml($hex); return [System.Drawing.Color]::FromArgb($a, $c.R, $c.G, $c.B) }

$bmp = New-Object System.Drawing.Bitmap $S, $S, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = "AntiAlias"; $g.PixelOffsetMode = "HighQuality"; $g.Clear([System.Drawing.Color]::Transparent)

# fundo: quadrado arredondado, diagonal violeta -> indigo
$bg = RoundRect 24 24 976 976 224
$br = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point $S, $S), (C "#8B6CFF"), (C "#33269F")
$g.FillPath($br, $bg)
# brilho suave no topo
$gl = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 24), (New-Object System.Drawing.Point 0, 564), (C "#FFFFFF" 70), (C "#FFFFFF" 0)
$g.SetClip($bg); $g.FillRectangle($gl, 0, 24, $S, 540); $g.ResetClip()

# cubo isometrico
$cx = 500; $cy = 440; $R = 300
$v = 0..5 | ForEach-Object { $a = (-90 + 60 * $_) * [Math]::PI / 180; New-Object System.Drawing.PointF ([float]($cx + $R * [Math]::Cos($a))), ([float]($cy + $R * [Math]::Sin($a))) }
$c = New-Object System.Drawing.PointF $cx, $cy
$faces = @(
    @{ pts = @($v[5], $v[0], $v[1], $c); a = 255 },   # topo
    @{ pts = @($v[5], $c, $v[3], $v[4]); a = 200 },   # esquerda
    @{ pts = @($c, $v[1], $v[2], $v[3]); a = 140 }    # direita
)
$edge = New-Object System.Drawing.Pen (C "#4331C4"), 18; $edge.LineJoin = "Round"
foreach ($f in $faces) {
    $g.FillPolygon((New-Object System.Drawing.SolidBrush (C "#FFFFFF" $f.a)), [System.Drawing.PointF[]]$f.pts)
    $g.DrawPolygon($edge, [System.Drawing.PointF[]]$f.pts)
}

# interruptor (mod ligado): anel escuro + pilula ciano + botao branco
$pw = 400; $ph = 200; $px = 560; $py = 690
$ring = RoundRect ($px - 30) ($py - 30) ($pw + 60) ($ph + 60) (($ph + 60) / 2)
$g.FillPath((New-Object System.Drawing.SolidBrush (C "#2A1F86")), $ring)
$pill = RoundRect $px $py $pw $ph ($ph / 2)
$pb = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point $px, $py), (New-Object System.Drawing.Point ($px + $pw), ($py + $ph)), (C "#5EEAD4"), (C "#22D3EE")
$g.FillPath($pb, $pill)
$g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#FFFFFF")), ($px + $pw - $ph + 22), ($py + 22), ($ph - 44), ($ph - 44))
$g.Dispose()

function Resize($src, $n) {
    $o = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $gg = [System.Drawing.Graphics]::FromImage($o)
    $gg.InterpolationMode = "HighQualityBicubic"; $gg.SmoothingMode = "HighQuality"; $gg.PixelOffsetMode = "HighQuality"; $gg.CompositingQuality = "HighQuality"
    $gg.DrawImage($src, 0, 0, $n, $n); $gg.Dispose(); return $o
}
function PngBytes($b) { $m = New-Object System.IO.MemoryStream; $b.Save($m, [System.Drawing.Imaging.ImageFormat]::Png); return , $m.ToArray() }

New-Item -ItemType Directory -Force (Join-Path $root "Assets") | Out-Null
$logo = Resize $bmp 256; $logo.Save((Join-Path $root "Assets\logo.png"), [System.Drawing.Imaging.ImageFormat]::Png); $logo.Dispose()

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$imgs = foreach ($n in $sizes) { $r = Resize $bmp $n; , (PngBytes $r); $r.Dispose() }
$ms = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $ms
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $n = $sizes[$i]; $len = $imgs[$i].Length
    $w.Write([byte]($(if ($n -ge 256) { 0 } else { $n }))); $w.Write([byte]($(if ($n -ge 256) { 0 } else { $n })))
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$len); $w.Write([uint32]$off)
    $off += $len
}
foreach ($b in $imgs) { $w.Write($b) }
$w.Flush(); [System.IO.File]::WriteAllBytes((Join-Path $root "app.ico"), $ms.ToArray())
$bmp.Dispose()
"ok: app.ico ({0} bytes) + Assets\logo.png" -f (Get-Item (Join-Path $root "app.ico")).Length

# Генерация многоразмерного app.ico (PNG-кадры) для LlamaToggle.exe
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$bg     = [System.Drawing.Color]::FromArgb(30, 30, 32)
$bg2    = [System.Drawing.Color]::FromArgb(46, 46, 52)
$accent = [System.Drawing.Color]::FromArgb(56, 176, 90)

function New-Frame([int]$S) {
    $bmp = New-Object System.Drawing.Bitmap($S, $S, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode     = 'AntiAlias'
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::Transparent)

    # --- скруглённая плитка с вертикальным градиентом ---
    $pad = [math]::Round($S * 0.06)
    $rad = [math]::Round($S * 0.22)
    $rect = New-Object System.Drawing.Rectangle($pad, $pad, ($S - 2*$pad), ($S - 2*$pad))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $rad * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $bg2, $bg, 90.0)
    $g.FillPath($grad, $path)

    # --- символ power: дуга с разрывом сверху + вертикальная палочка ---
    $cx = $S / 2.0; $cy = $S / 2.0
    $r  = $S * 0.26
    $thick = [math]::Max(2.0, $S * 0.085)
    $pen = New-Object System.Drawing.Pen($accent, $thick)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $arc = New-Object System.Drawing.RectangleF(($cx - $r), ($cy - $r), (2*$r), (2*$r))
    # дуга 300 градусов, разрыв сверху (старт -60, развёртка 300)
    $g.DrawArc($pen, $arc, -240, 300)
    # вертикальная палочка сверху
    $g.DrawLine($pen, [single]$cx, [single]($cy - $r*1.05), [single]$cx, [single]($cy - $r*0.15))

    $pen.Dispose(); $grad.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-Frame $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += ,@($s, $ms.ToArray())
    $bmp.Dispose(); $ms.Dispose()
}

# --- сборка .ico контейнера с PNG-кадрами ---
$out = "$PSScriptRoot\app.ico"
$fs = [System.IO.File]::Create($out)
$bw = New-Object System.IO.BinaryWriter($fs)
$n = $pngs.Count
$bw.Write([uint16]0)      # reserved
$bw.Write([uint16]1)      # type = icon
$bw.Write([uint16]$n)     # count

$offset = 6 + 16 * $n
foreach ($p in $pngs) {
    $s = [int]$p[0]; $data = [byte[]]$p[1]
    $bw.Write([byte]($(if ($s -ge 256) {0} else {$s})))  # width  (0 = 256)
    $bw.Write([byte]($(if ($s -ge 256) {0} else {$s})))  # height
    $bw.Write([byte]0)       # palette
    $bw.Write([byte]0)       # reserved
    $bw.Write([uint16]1)     # planes
    $bw.Write([uint16]32)    # bpp
    $bw.Write([uint32]$data.Length)
    $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($p in $pngs) { $bw.Write([byte[]]$p[1]) }
$bw.Flush(); $bw.Close(); $fs.Close()
Write-Host "OK -> $out  ($((Get-Item $out).Length) bytes, $n frames)" -ForegroundColor Green

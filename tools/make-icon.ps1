# Generates FitGirlLauncher\Assets\app.ico: the app icon (pink->purple rounded square,
# white game controller), PNG-compressed at 16-256 px. Uses System.Drawing, so run it
# in Windows PowerShell 5.1:
#   powershell -File tools\make-icon.ps1 -OutIco FitGirlLauncher\Assets\app.ico
# Optional -PreviewDir <folder> also writes icon-<size>.png files for checking.

param([string]$OutIco, [string]$PreviewDir)

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$size) {
    # Draw at 4x then downscale for clean edges at every size.
    $s = $size * 4
    $big = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($big)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::Transparent)

    # Small sizes use less padding so the shape stays big enough to read.
    $pad = if ($size -le 24) { $s * 0.02 } else { $s * 0.06 }
    $box = $s - 2 * $pad
    $radius = $box * 0.24
    $path = New-RoundedRectPath $pad $pad $box $box $radius

    # Pink -> purple diagonal gradient (same colors as the app's AccentGradient).
    $rect = New-Object System.Drawing.RectangleF $pad, $pad, $box, $box
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.Color]::FromArgb(255, 0xFF, 0x5C, 0x8A)),
        ([System.Drawing.Color]::FromArgb(255, 0x8B, 0x5C, 0xF6)), 45.0
    $g.FillPath($grad, $path)

    # Soft top highlight for a bit of depth (skipped at tiny sizes).
    if ($size -ge 32) {
        $hlRect = New-Object System.Drawing.RectangleF $pad, $pad, $box, ($box * 0.5)
        $hl = New-Object System.Drawing.Drawing2D.LinearGradientBrush $hlRect,
            ([System.Drawing.Color]::FromArgb(60, 255, 255, 255)),
            ([System.Drawing.Color]::FromArgb(0, 255, 255, 255)), 90.0
        $g.SetClip($path)
        $g.FillRectangle($hl, $hlRect)
        $g.ResetClip()
    }

    # White game controller glyph (Segoe MDL2 Assets U+E7FC), centered.
    # Drawn as a path so it can be thickened: the font's outline is thin and
    # disappears at 16-24 px, so small sizes get a bigger glyph and a white stroke.
    $glyph = [string][char]0xE7FC
    $glyphScale = if ($size -le 24) { 0.70 } elseif ($size -le 48) { 0.62 } else { 0.56 }
    $stroke = if ($size -le 16) { $s * 0.05 } elseif ($size -le 24) { $s * 0.035 } elseif ($size -le 48) { $s * 0.018 } else { 0 }
    $family = New-Object System.Drawing.FontFamily 'Segoe MDL2 Assets'
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = 'Center'
    $fmt.LineAlignment = 'Center'
    $fmt.FormatFlags = 'NoClip'

    function Add-GlyphPath([single]$dy) {
        $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
        $r = New-Object System.Drawing.RectangleF $pad, ($pad + $dy), $box, $box
        $gp.AddString($glyph, $family, 0, [single]($box * $glyphScale), $r, $fmt)
        return $gp
    }

    if ($size -ge 32) {
        # faint drop shadow under the glyph
        $shadowPath = Add-GlyphPath ($box * 0.045)
        $shadow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70, 40, 10, 60))
        $g.FillPath($shadow, $shadowPath)
        if ($stroke -gt 0) { $g.DrawPath((New-Object System.Drawing.Pen $shadow.Color, $stroke), $shadowPath) }
    }
    $glyphPath = Add-GlyphPath ($box * 0.02)
    $g.FillPath([System.Drawing.Brushes]::White, $glyphPath)
    if ($stroke -gt 0) {
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), $stroke
        $pen.LineJoin = 'Round'
        $g.DrawPath($pen, $glyphPath)
    }
    $g.Dispose()

    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g2 = [System.Drawing.Graphics]::FromImage($bmp)
    $g2.InterpolationMode = 'HighQualityBicubic'
    $g2.PixelOffsetMode = 'HighQuality'
    $g2.SmoothingMode = 'AntiAlias'
    $g2.DrawImage($big, 0, 0, $size, $size)
    $g2.Dispose()
    $big.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @()
foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($PreviewDir) { $bmp.Save((Join-Path $PreviewDir "icon-$size.png"), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
    $pngs += , @($size, $ms.ToArray())
}

# ICO container with PNG-compressed entries (supported since Windows Vista).
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($entry in $pngs) {
    $size = $entry[0]; $data = $entry[1]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$data.Length); $w.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($entry in $pngs) { $w.Write([byte[]]$entry[1]) }
$w.Flush()
[System.IO.File]::WriteAllBytes($OutIco, $out.ToArray())
"Wrote $OutIco ($($out.Length) bytes, sizes: $($sizes -join ', '))"

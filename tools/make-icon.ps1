# Builds assets\icon.ico (16/32/48/256 px PNG frames): the letter ح in Aref Ruqaa, light on the app's dark gray.
param([string]$Root = (Split-Path $PSScriptRoot))
Add-Type -AssemblyName System.Drawing
$fonts = New-Object Drawing.Text.PrivateFontCollection
$fonts.AddFontFile("$Root\assets\ArefRuqaa-Regular.ttf")
$family = $fonts.Families[0]
$frames = foreach ($size in 16, 32, 48, 256, 1024) {
    $bmp = New-Object Drawing.Bitmap $size, $size
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $r = [Math]::Max(2, [int]($size * 0.22))   # rounded square
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90); $path.AddArc($size - 2 * $r - 1, 0, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($size - 2 * $r - 1, $size - 2 * $r - 1, 2 * $r, 2 * $r, 0, 90); $path.AddArc(0, $size - 2 * $r - 1, 2 * $r, 2 * $r, 90, 90)
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(43, 43, 43))), $path)
    $font = New-Object Drawing.Font $family, ($size * 0.62), ([Drawing.FontStyle]::Regular), ([Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object Drawing.StringFormat; $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
    $g.DrawString("ح", $font, (New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(235, 235, 235))), (New-Object Drawing.RectangleF 0, (-$size * 0.08), $size, $size), $fmt)
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    if ($size -eq 1024) { [IO.File]::WriteAllBytes("$Root\mac\icon.png", $ms.ToArray()); continue }   # the Mac build makes its icon from this
    ,@($size, $ms.ToArray())
}

$out = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $s = $f[0]; $data = $f[1]
    $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256))   # 256 is stored as 0
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$data.Length); $w.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) { $w.Write($f[1]) }
[IO.File]::WriteAllBytes("$Root\assets\icon.ico", $out.ToArray())

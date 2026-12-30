# Draws src/AblaufPilot.App/app.ico. Only needed when the icon changes.
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\AblaufPilot.App\app.ico'
$pngs = foreach ($s in 16, 20, 24, 32, 48, 64, 256) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.ScaleTransform($s / 64, $s / 64)
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    foreach ($a in @(2, 2, 180), @(34, 2, 270), @(34, 34, 0), @(2, 34, 90)) { $p.AddArc($a[0], $a[1], 28, 28, $a[2], 90) }
    $p.CloseFigure()
    $f = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Point 0, 0), (New-Object Drawing.Point 0, 64), ([Drawing.Color]::FromArgb(74, 144, 255)), ([Drawing.Color]::FromArgb(28, 84, 214))
    $g.FillPath($f, $p)
    $w = New-Object Drawing.Pen ([Drawing.Color]::White), 5; $w.StartCap = 'Round'; $w.EndCap = 'Round'
    $c = New-Object Drawing.Drawing2D.GraphicsPath; $c.AddBezier(19, 20, 44, 20, 20, 44, 45, 44); $g.DrawPath($w, $c)
    $g.FillEllipse([Drawing.Brushes]::White, 12, 13, 14, 14); $g.FillEllipse([Drawing.Brushes]::White, 38, 37, 14, 14)
    $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{ Size = $s; Data = $m.ToArray() }
}
$ms = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $ms
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $at = 6 + 16 * $pngs.Count
foreach ($i in $pngs) { $n = [byte]($i.Size % 256); $w.Write($n); $w.Write($n); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i.Data.Length); $w.Write([uint32]$at); $at += $i.Data.Length }
foreach ($i in $pngs) { $w.Write([byte[]]$i.Data) }
[IO.File]::WriteAllBytes([IO.Path]::GetFullPath($out), $ms.ToArray())

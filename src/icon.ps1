# Draw the app's translation symbol at each Windows icon size.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$frames = @()
$sizes = @(16,24,32,48,64,128,256)
foreach($side in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($side,$side)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($side / 64.0,$side / 64.0)
    $tile = [Drawing.Drawing2D.GraphicsPath]::new()
    $tile.AddArc(1,1,26,26,180,90)
    $tile.AddArc(37,1,26,26,270,90)
    $tile.AddArc(37,37,26,26,0,90)
    $tile.AddArc(1,37,26,26,90,90)
    $tile.CloseFigure()
    $blue = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(0,103,192))
    $g.FillPath($blue,$tile)
    $pen = [Drawing.Pen]::new([Drawing.Color]::White,4.0)
    $pen.EndCap = $pen.StartCap = [Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($pen,22,11,22,17)
    $g.DrawLine($pen,9,17,37,17)
    $g.DrawBezier($pen,31,17,29,28,22,37,10,43)
    $g.DrawBezier($pen,15,23,18,30,23,35,29,38)
    $g.DrawLine($pen,29,52,41,24)
    $g.DrawLine($pen,41,24,53,52)
    $g.DrawLine($pen,34,43,48,43)
    $stream=[IO.MemoryStream]::new()
    $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $frames+=,($stream.ToArray())
    foreach($obj in $stream,$blue,$pen,$tile,$g,$bitmap){$obj.Dispose()}
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'App.ico')))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;++$i) {
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length)
        $writer.Write([uint32]$offset)
        $offset+=$frames[$i].Length
    }
    foreach($frame in $frames){$writer.Write([byte[]]$frame)}
}finally{$writer.Dispose()}

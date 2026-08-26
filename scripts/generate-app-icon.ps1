[CmdletBinding()]
param(
    [string]$OutputDirectory = "src/PcBridge.Client/Assets"
)

$ErrorActionPreference = "Stop"
$workspacePath = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$resolvedOutput = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) {
    [System.IO.Path]::GetFullPath($OutputDirectory)
} else {
    [System.IO.Path]::GetFullPath((Join-Path $workspacePath $OutputDirectory))
}
$workspacePrefix = $workspacePath.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
if (-not $resolvedOutput.StartsWith($workspacePrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "아이콘 출력 경로는 작업 폴더 내부여야 합니다: $resolvedOutput"
}

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Path $resolvedOutput -Force | Out-Null

function New-RoundedRectanglePath(
    [System.Drawing.RectangleF]$Rectangle,
    [single]$Radius
) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = $Radius * 2
    $arc = [System.Drawing.RectangleF]::new($Rectangle.X, $Rectangle.Y, $diameter, $diameter)
    $path.AddArc($arc, 180, 90)
    $arc.X = $Rectangle.Right - $diameter
    $path.AddArc($arc, 270, 90)
    $arc.Y = $Rectangle.Bottom - $diameter
    $path.AddArc($arc, 0, 90)
    $arc.X = $Rectangle.Left
    $path.AddArc($arc, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-PcBridgeBitmap([int]$Size) {
    $scale = [single]($Size / 256.0)
    $bitmap = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

        $navy = [System.Drawing.ColorTranslator]::FromHtml("#0C2D62")
        $blue = [System.Drawing.ColorTranslator]::FromHtml("#1B64DA")
        $white = [System.Drawing.Color]::White
        $navyBrush = [System.Drawing.SolidBrush]::new($navy)
        $whiteBrush = [System.Drawing.SolidBrush]::new($white)
        $bridgePen = [System.Drawing.Pen]::new($blue, 14 * $scale)
        $supportPen = [System.Drawing.Pen]::new($blue, 7 * $scale)
        $bridgePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $bridgePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $bridgePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $supportPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $supportPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        try {
            $tilePath = New-RoundedRectanglePath `
                ([System.Drawing.RectangleF]::new(8 * $scale, 8 * $scale, 240 * $scale, 240 * $scale)) `
                (48 * $scale)
            try { $graphics.FillPath($navyBrush, $tilePath) } finally { $tilePath.Dispose() }

            $bridgePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
            try {
                $bridgePath.AddBezier(
                    58 * $scale, 121 * $scale,
                    76 * $scale, 62 * $scale,
                    180 * $scale, 62 * $scale,
                    198 * $scale, 121 * $scale)
                $graphics.DrawPath($bridgePen, $bridgePath)
            } finally { $bridgePath.Dispose() }
            $graphics.DrawLine($bridgePen, 58 * $scale, 121 * $scale, 198 * $scale, 121 * $scale)
            foreach ($x in @(94, 128, 162)) {
                $graphics.DrawLine($supportPen, $x * $scale, 82 * $scale, $x * $scale, 119 * $scale)
            }

            foreach ($x in @(34, 144)) {
                $monitorPath = New-RoundedRectanglePath `
                    ([System.Drawing.RectangleF]::new($x * $scale, 128 * $scale, 78 * $scale, 58 * $scale)) `
                    (11 * $scale)
                try { $graphics.FillPath($whiteBrush, $monitorPath) } finally { $monitorPath.Dispose() }

                $screenPath = New-RoundedRectanglePath `
                    ([System.Drawing.RectangleF]::new(($x + 11) * $scale, 139 * $scale, 56 * $scale, 32 * $scale)) `
                    (5 * $scale)
                try { $graphics.FillPath($navyBrush, $screenPath) } finally { $screenPath.Dispose() }

                $stand = [System.Drawing.PointF[]]@(
                    [System.Drawing.PointF]::new(($x + 31) * $scale, 183 * $scale),
                    [System.Drawing.PointF]::new(($x + 47) * $scale, 183 * $scale),
                    [System.Drawing.PointF]::new(($x + 52) * $scale, 201 * $scale),
                    [System.Drawing.PointF]::new(($x + 26) * $scale, 201 * $scale)
                )
                $graphics.FillPolygon($whiteBrush, $stand)
                $basePath = New-RoundedRectanglePath `
                    ([System.Drawing.RectangleF]::new(($x + 18) * $scale, 197 * $scale, 42 * $scale, 10 * $scale)) `
                    (5 * $scale)
                try { $graphics.FillPath($whiteBrush, $basePath) } finally { $basePath.Dispose() }
            }
        }
        finally {
            $supportPen.Dispose()
            $bridgePen.Dispose()
            $whiteBrush.Dispose()
            $navyBrush.Dispose()
        }
    }
    finally {
        $graphics.Dispose()
    }
    return $bitmap
}

function Convert-BitmapToPngBytes([System.Drawing.Bitmap]$Bitmap) {
    $stream = [System.IO.MemoryStream]::new()
    try {
        $Bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return ,$stream.ToArray()
    }
    finally {
        $stream.Dispose()
    }
}

$sourceBitmap = New-PcBridgeBitmap 1024
try {
    $sourceBitmap.Save(
        (Join-Path $resolvedOutput "PCBridge.Icon.Source.png"),
        [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $sourceBitmap.Dispose()
}

$previewBitmap = New-PcBridgeBitmap 256
try {
    $previewBitmap.Save(
        (Join-Path $resolvedOutput "PCBridge.Icon.Preview.png"),
        [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $previewBitmap.Dispose()
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = foreach ($size in $sizes) {
    $bitmap = New-PcBridgeBitmap $size
    try {
        [pscustomobject]@{ Size = $size; Data = Convert-BitmapToPngBytes $bitmap }
    }
    finally {
        $bitmap.Dispose()
    }
}

$iconPath = Join-Path $resolvedOutput "PCBridge.ico"
$file = [System.IO.File]::Create($iconPath)
$writer = [System.IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset = 6 + (16 * $frames.Count)
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -eq 256) { [byte]0 } else { [byte]$frame.Size }
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Data.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Data.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Data) }
}
finally {
    $writer.Dispose()
    $file.Dispose()
}

Write-Host "PC Bridge 아이콘 생성 완료"
Write-Host "  ICO: $iconPath"
Write-Host "  PNG: $(Join-Path $resolvedOutput 'PCBridge.Icon.Preview.png')"

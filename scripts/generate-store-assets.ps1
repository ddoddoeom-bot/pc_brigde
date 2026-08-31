[CmdletBinding()]
param(
    [string]$Source,
    [string]$Destination
)

$ErrorActionPreference = "Stop"
$Source = if ([string]::IsNullOrWhiteSpace($Source)) { Join-Path $PSScriptRoot "..\src\PcBridge.Client\Assets\PCBridge.Icon.Source.png" } else { $Source }
$Destination = if ([string]::IsNullOrWhiteSpace($Destination)) { Join-Path $PSScriptRoot "..\installer\PcBridge.StorePackage\Assets" } else { $Destination }
Add-Type -AssemblyName System.Drawing
$resolvedSource = [System.IO.Path]::GetFullPath($Source)
$resolvedDestination = [System.IO.Path]::GetFullPath($Destination)
if (-not (Test-Path -LiteralPath $resolvedSource -PathType Leaf)) { throw "아이콘 원본이 없습니다: $resolvedSource" }
New-Item -ItemType Directory -Path $resolvedDestination -Force | Out-Null

$sourceImage = [System.Drawing.Image]::FromFile($resolvedSource)
try {
    foreach ($asset in @(
        @{ Name = "StoreLogo.png"; Width = 50; Height = 50 },
        @{ Name = "Square44x44Logo.png"; Width = 44; Height = 44 },
        @{ Name = "Square150x150Logo.png"; Width = 150; Height = 150 },
        @{ Name = "StoreListing300x300.png"; Width = 300; Height = 300 },
        @{ Name = "Wide310x150Logo.png"; Width = 310; Height = 150 }
    )) {
        $bitmap = [System.Drawing.Bitmap]::new($asset.Width, $asset.Height)
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.Clear([System.Drawing.Color]::Transparent)
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $scale = [Math]::Min($asset.Width / $sourceImage.Width, $asset.Height / $sourceImage.Height)
                $width = [Math]::Max(1, [int][Math]::Round($sourceImage.Width * $scale))
                $height = [Math]::Max(1, [int][Math]::Round($sourceImage.Height * $scale))
                $x = [int](($asset.Width - $width) / 2)
                $y = [int](($asset.Height - $height) / 2)
                $graphics.DrawImage($sourceImage, $x, $y, $width, $height)
            }
            finally { $graphics.Dispose() }
            $bitmap.Save((Join-Path $resolvedDestination $asset.Name), [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $bitmap.Dispose() }
    }
}
finally { $sourceImage.Dispose() }

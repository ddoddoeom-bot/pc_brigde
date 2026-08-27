[CmdletBinding()]
param(
    [string]$VersionProps = (Join-Path $PSScriptRoot "..\Directory.Build.props")
)

$ErrorActionPreference = "Stop"
$resolvedVersionProps = [System.IO.Path]::GetFullPath($VersionProps)
if (-not (Test-Path -LiteralPath $resolvedVersionProps -PathType Leaf)) {
    throw "버전 속성 파일을 찾을 수 없습니다: $resolvedVersionProps"
}

[xml]$document = Get-Content -LiteralPath $resolvedVersionProps -Raw
$productNode = $document.SelectSingleNode("/Project/PropertyGroup/PcBridgeVersion")
if ($null -eq $productNode) {
    throw "PcBridgeVersion이 필요합니다."
}

$current = [System.Version]::Parse($productNode.InnerText.Trim())
if ($current.Major -lt 0 -or $current.Minor -lt 0) {
    throw "현재 제품 버전이 올바르지 않습니다: $($productNode.InnerText)"
}
$nextMinor = $current.Minor + 1
$nextProduct = "$($current.Major).$nextMinor.0"
$productNode.InnerText = $nextProduct

$temporaryPath = $resolvedVersionProps + ".new"
$settings = [System.Xml.XmlWriterSettings]::new()
$settings.Indent = $true
$settings.Encoding = [System.Text.UTF8Encoding]::new($false)
try {
    $writer = [System.Xml.XmlWriter]::Create($temporaryPath, $settings)
    try {
        $document.Save($writer)
    }
    finally {
        $writer.Dispose()
    }
    Move-Item -LiteralPath $temporaryPath -Destination $resolvedVersionProps -Force
}
finally {
    if (Test-Path -LiteralPath $temporaryPath) {
        Remove-Item -LiteralPath $temporaryPath -Force
    }
}

Write-Output $nextProduct

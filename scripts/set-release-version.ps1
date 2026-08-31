[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version,
    [string]$VersionProps
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($VersionProps)) {
    $VersionProps = Join-Path $PSScriptRoot "..\Directory.Build.props"
}
$resolvedVersionProps = [System.IO.Path]::GetFullPath($VersionProps)
if (-not (Test-Path -LiteralPath $resolvedVersionProps -PathType Leaf)) {
    throw "버전 속성 파일을 찾을 수 없습니다: $resolvedVersionProps"
}

$parsed = [System.Version]::Parse($Version)
if ($parsed.Revision -ge 0) {
    throw "제품 버전은 major.minor.patch 세 부분만 허용합니다: $Version"
}

[xml]$document = Get-Content -LiteralPath $resolvedVersionProps -Raw
$productNode = $document.SelectSingleNode("/Project/PropertyGroup/PcBridgeVersion")
if ($null -eq $productNode) {
    throw "PcBridgeVersion이 필요합니다."
}
$productNode.InnerText = $Version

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
    [System.IO.File]::AppendAllText(
        $temporaryPath,
        [System.Environment]::NewLine,
        [System.Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $temporaryPath -Destination $resolvedVersionProps -Force
}
finally {
    if (Test-Path -LiteralPath $temporaryPath) {
        Remove-Item -LiteralPath $temporaryPath -Force
    }
}

Write-Output $Version

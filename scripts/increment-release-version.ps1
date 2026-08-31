[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("Major", "Minor", "Patch")]
    [string]$Part,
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
$nextProduct = switch ($Part) {
    "Major" { "$($current.Major + 1).0.0" }
    "Minor" { "$($current.Major).$($current.Minor + 1).0" }
    "Patch" { "$($current.Major).$($current.Minor).$($current.Build + 1)" }
}

& (Join-Path $PSScriptRoot "set-release-version.ps1") `
    -Version $nextProduct `
    -VersionProps $resolvedVersionProps

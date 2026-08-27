[CmdletBinding()]
param(
    [string]$OutputRoot = "artifacts",
    [string]$VersionProps = (Join-Path $PSScriptRoot "..\Directory.Build.props"),
    [string]$PortableScript = (Join-Path $PSScriptRoot "publish-portable.ps1"),
    [string]$InstallerScript = (Join-Path $PSScriptRoot "publish-installer.ps1")
)

$ErrorActionPreference = "Stop"
$incrementScript = Join-Path $PSScriptRoot "increment-release-version.ps1"
foreach ($requiredScript in @($incrementScript, $PortableScript, $InstallerScript)) {
    if (-not (Test-Path -LiteralPath $requiredScript -PathType Leaf)) {
        throw "공식 배포 스크립트를 찾을 수 없습니다: $requiredScript"
    }
}

$releaseVersion = & $incrementScript -VersionProps $VersionProps
& $PortableScript -OutputRoot $OutputRoot
& $InstallerScript -OutputRoot $OutputRoot

Write-Host "공식 배포 완료 · 버전 $releaseVersion"

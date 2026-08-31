[CmdletBinding()]
param(
    [string]$OutputRoot = "artifacts",
    [string]$Version,
    [string]$VersionProps,
    [string]$PortableScript,
    [string]$InstallerScript,
    [string]$StoreScript,
    [string]$CertificatePath,
    [string]$CertificatePasswordEnvironmentVariable = "PCBRIDGE_SIGNING_PASSWORD",
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [string]$SignToolPath,
    [switch]$RequireTrustedSignature
)

$ErrorActionPreference = "Stop"
$VersionProps = if ([string]::IsNullOrWhiteSpace($VersionProps)) {
    Join-Path $PSScriptRoot "..\Directory.Build.props"
} else { $VersionProps }
$PortableScript = if ([string]::IsNullOrWhiteSpace($PortableScript)) {
    Join-Path $PSScriptRoot "publish-portable.ps1"
} else { $PortableScript }
$InstallerScript = if ([string]::IsNullOrWhiteSpace($InstallerScript)) {
    Join-Path $PSScriptRoot "publish-installer.ps1"
} else { $InstallerScript }
$StoreScript = if ([string]::IsNullOrWhiteSpace($StoreScript)) {
    Join-Path $PSScriptRoot "publish-store.ps1"
} else { $StoreScript }
$setVersionScript = Join-Path $PSScriptRoot "set-release-version.ps1"
foreach ($requiredScript in @($setVersionScript, $PortableScript, $InstallerScript, $StoreScript)) {
    if (-not (Test-Path -LiteralPath $requiredScript -PathType Leaf)) {
        throw "공식 배포 스크립트를 찾을 수 없습니다: $requiredScript"
    }
}
if ($RequireTrustedSignature -and [string]::IsNullOrWhiteSpace($CertificatePath)) {
    throw "신뢰 코드 서명 인증서가 필요합니다. -CertificatePath를 지정하세요."
}
if ($RequireTrustedSignature -and -not (Test-Path -LiteralPath $CertificatePath -PathType Leaf)) {
    throw "신뢰 코드 서명 인증서를 찾을 수 없습니다: $CertificatePath"
}

$releaseVersion = if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$versionDocument = Get-Content -LiteralPath $VersionProps -Raw
    $currentVersion = $versionDocument.SelectSingleNode("/Project/PropertyGroup/PcBridgeVersion")
    if ($null -eq $currentVersion) { throw "PcBridgeVersion이 필요합니다." }
    $currentVersion.InnerText.Trim()
} else {
    & $setVersionScript -Version $Version -VersionProps $VersionProps
}
$publishParameters = @{ OutputRoot = $OutputRoot }
if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
    $publishParameters.CertificatePath = $CertificatePath
    $publishParameters.CertificatePasswordEnvironmentVariable = $CertificatePasswordEnvironmentVariable
    $publishParameters.TimestampUrl = $TimestampUrl
    if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
        $publishParameters.SignToolPath = $SignToolPath
    }
}
& $PortableScript @publishParameters
& $InstallerScript @publishParameters
& $StoreScript @publishParameters

Write-Host "공식 배포 완료 · 버전 $releaseVersion"

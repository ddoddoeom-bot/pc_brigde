[CmdletBinding()]
param(
    [string]$OutputRoot = "artifacts",
    [string]$Version,
    [string]$VersionProps,
    [string]$PortableScript,
    [string]$InstallerScript,
    [string]$StoreScript,
    [string]$SbomScript,
    [string]$CertificatePath,
    [string]$CertificatePasswordEnvironmentVariable = "PCBRIDGE_SIGNING_PASSWORD",
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [string]$SignToolPath,
    [string]$PackageName,
    [string]$Publisher,
    [string]$PublisherDisplayName,
    [ValidateRange(0, 65535)]
    [int]$StoreRevision = 0,
    [switch]$StoreSubmission,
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
$SbomScript = if ([string]::IsNullOrWhiteSpace($SbomScript)) {
    Join-Path $PSScriptRoot "generate-sbom.ps1"
} else { $SbomScript }
$setVersionScript = Join-Path $PSScriptRoot "set-release-version.ps1"
foreach ($requiredScript in @($setVersionScript, $PortableScript, $InstallerScript, $StoreScript, $SbomScript)) {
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
if ($StoreSubmission) {
    foreach ($requiredIdentity in @("PackageName", "Publisher", "PublisherDisplayName")) {
        if (-not $PSBoundParameters.ContainsKey($requiredIdentity) -or
            [string]::IsNullOrWhiteSpace([string]$PSBoundParameters[$requiredIdentity])) {
            throw "Store 제출에는 -$requiredIdentity Partner Center 값이 필요합니다."
        }
    }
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
$storeParameters = $publishParameters.Clone()
foreach ($identityParameter in @("PackageName", "Publisher", "PublisherDisplayName")) {
    if ($PSBoundParameters.ContainsKey($identityParameter)) {
        $storeParameters[$identityParameter] = $PSBoundParameters[$identityParameter]
    }
}
if ($StoreSubmission) { $storeParameters.StoreSubmission = $true }
$storeParameters.StoreRevision = $StoreRevision
& $StoreScript @storeParameters
& $SbomScript -WorkspaceRoot ([System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))) `
    -VersionProps $VersionProps `
    -OutputPath (Join-Path $OutputRoot "PCBridge.sbom.cdx.json")

if ($RequireTrustedSignature) {
    Write-Host "OFFICIAL RELEASE BUILD COMPLETE - version $releaseVersion"
} else {
    Write-Host "LOCAL RELEASE CANDIDATE BUILD COMPLETE - version $releaseVersion - unsigned"
}

[CmdletBinding()]
param(
    [string]$OutputRoot = "artifacts",
    [string]$VersionProps,
    [string]$WackReport,
    [ValidateRange(0, 65535)]
    [int]$StoreRevision = 0,
    [switch]$RequireTrustedSignature,
    [switch]$RequireWackPass
)

$ErrorActionPreference = "Stop"
$workspacePath = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$VersionProps = if ([string]::IsNullOrWhiteSpace($VersionProps)) {
    Join-Path $workspacePath "Directory.Build.props"
} else { [System.IO.Path]::GetFullPath($VersionProps) }
$resolvedOutputRoot = if ([System.IO.Path]::IsPathRooted($OutputRoot)) {
    [System.IO.Path]::GetFullPath($OutputRoot)
} else { [System.IO.Path]::GetFullPath((Join-Path $workspacePath $OutputRoot)) }
$WackReport = if ([string]::IsNullOrWhiteSpace($WackReport)) {
    Join-Path $resolvedOutputRoot "v1-evidence\wack\report.xml"
} else { [System.IO.Path]::GetFullPath($WackReport) }

[xml]$versionDocument = Get-Content -LiteralPath $VersionProps -Raw
$version = $versionDocument.SelectSingleNode("/Project/PropertyGroup/PcBridgeVersion").InnerText.Trim()
if ($version -notmatch '^1\.[0-9]+\.[0-9]+$') {
    throw "A 1.x release version is required. Current value: $version"
}

$portableExe = Join-Path $resolvedOutputRoot "PCBridge-Portable\PCBridge.exe"
$portableZip = Join-Path $resolvedOutputRoot "PCBridge-Portable.zip"
$installedExe = Join-Path $resolvedOutputRoot "PCBridge-Installed\PCBridge.exe"
$msi = Join-Path $resolvedOutputRoot "PCBridge-Setup.msi"
$msix = Join-Path $resolvedOutputRoot "PCBridge.msix"
$sbom = Join-Path $resolvedOutputRoot "PCBridge.sbom.cdx.json"
$artifacts = @($portableExe, $portableZip, $installedExe, $msi, $msix, $sbom)
foreach ($artifact in $artifacts) {
    if (-not (Test-Path -LiteralPath $artifact -PathType Leaf)) {
        throw "Required 1.0 artifact is missing: $artifact"
    }
}

foreach ($executable in @($portableExe, $installedExe)) {
    $productVersion = (Get-Item -LiteralPath $executable).VersionInfo.ProductVersion
    if ($productVersion -ne $version) {
        throw "Executable version mismatch: $executable - $productVersion / $version"
    }
    if ($RequireTrustedSignature -and (Get-AuthenticodeSignature -LiteralPath $executable).Status -ne 'Valid') {
        throw "A trusted executable signature is required: $executable"
    }
}
if ($RequireTrustedSignature -and (Get-AuthenticodeSignature -LiteralPath $msi).Status -ne 'Valid') {
    throw "A trusted MSI signature is required: $msi"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
function Read-ZipEntries([string]$Path) {
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try { return @($archive.Entries | ForEach-Object { $_.FullName.Replace('\', '/') }) }
    finally { $archive.Dispose() }
}
function Read-ZipText([string]$Path, [string]$EntryName) {
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entry = $archive.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq $EntryName } | Select-Object -First 1
        if ($null -eq $entry) { throw "ZIP entry is missing: $EntryName" }
        $reader = [System.IO.StreamReader]::new($entry.Open())
        try { return $reader.ReadToEnd() }
        finally { $reader.Dispose() }
    }
    finally { $archive.Dispose() }
}

$portableEntries = Read-ZipEntries $portableZip
$downloadName = [string]::Concat([char[]](0xB2E4, 0xC6B4, 0xB85C, 0xB4DC))
$downloadPattern = [regex]::Escape($downloadName)
if (($portableEntries | Where-Object { $_ -match '(^|/)\.pcbridge(/|$)' -or $_ -match '(^|/)downloads?(/|$)' -or $_ -match "(^|/)$downloadPattern(/|$)" }).Count -gt 0) {
    throw "The portable ZIP contains user data or a download folder."
}
if (($portableEntries | Where-Object { $_ -match '(?i)(relay|server).*\.exe$' }).Count -gt 0) {
    throw "The portable ZIP contains a relay or server executable."
}

$msixEntries = Read-ZipEntries $msix
foreach ($required in @('AppxManifest.xml', 'PCBridge.exe', 'en-US/PCBridge.resources.dll', 'ko-KR/PCBridge.resources.dll')) {
    if ($required -notin $msixEntries) { throw "Required MSIX entry is missing: $required" }
}
[xml]$appxManifest = Read-ZipText $msix 'AppxManifest.xml'
$packageVersion = $appxManifest.Package.Identity.Version
if ($packageVersion -ne "$version.$StoreRevision") {
    throw "MSIX version mismatch: $packageVersion / $version.$StoreRevision"
}

$sbomDocument = Get-Content -LiteralPath $sbom -Raw | ConvertFrom-Json
if ($sbomDocument.bomFormat -ne 'CycloneDX' -or $sbomDocument.specVersion -ne '1.5') {
    throw "The release SBOM is not CycloneDX 1.5."
}
if ($sbomDocument.metadata.component.version -ne $version -or @($sbomDocument.components).Count -eq 0) {
    throw "The release SBOM version or component list is invalid."
}

if ($RequireWackPass) {
    if (-not (Test-Path -LiteralPath $WackReport -PathType Leaf)) { throw "WACK report is missing: $WackReport" }
    if ((Get-Item -LiteralPath $WackReport).LastWriteTimeUtc -lt (Get-Item -LiteralPath $msix).LastWriteTimeUtc) {
        throw "WACK report is older than the MSIX. Run WACK against the current package."
    }
    [xml]$wack = Get-Content -LiteralPath $WackReport -Raw
    if ($wack.REPORT.OVERALL_RESULT -ne 'PASS') {
        throw "WACK overall result is not PASS: $($wack.REPORT.OVERALL_RESULT)"
    }
    $mandatoryIssues = @($wack.SelectNodes('//TEST[(RESULT="FAIL" or RESULT="WARNING") and @OPTIONAL!="TRUE"]'))
    if ($mandatoryIssues.Count -gt 0) {
        throw "WACK has mandatory failures or warnings: $($mandatoryIssues.Count)"
    }
}

$hashManifest = Join-Path $resolvedOutputRoot "release-sha256.txt"
$hashLines = foreach ($artifact in @($portableZip, $msi, $msix, $sbom)) {
    $hash = Get-FileHash -LiteralPath $artifact -Algorithm SHA256
    "$($hash.Hash.ToLowerInvariant())  $([System.IO.Path]::GetFileName($artifact))"
}
Set-Content -LiteralPath $hashManifest -Value $hashLines -Encoding ascii

Write-Host "PC Bridge $version local release verification passed"
Write-Host "  Portable/Installed executable versions match"
Write-Host "  ZIP/MSIX payload checks passed"
Write-Host "  CycloneDX SBOM checks passed"
Write-Host "  SHA-256: $hashManifest"
if ($RequireWackPass) { Write-Host "  WACK: PASS" }
if (-not $RequireTrustedSignature) { Write-Host "  Code signing remains an external release gate" }

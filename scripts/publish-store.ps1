[CmdletBinding()]
param(
    [string]$OutputRoot = "artifacts",
    [string]$PackageName = "PCBridge.Development",
    [string]$Publisher = "CN=PCBridgeDevelopment",
    [string]$PublisherDisplayName = "PC Bridge Development",
    [ValidateRange(0, 65535)]
    [int]$StoreRevision = 0,
    [string]$VersionProps,
    [string]$PublishedClientDirectory,
    [string]$MakeAppxPath,
    [string]$CertificatePath,
    [string]$CertificatePasswordEnvironmentVariable = "PCBRIDGE_SIGNING_PASSWORD",
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [string]$SignToolPath,
    [switch]$StoreSubmission
)

$ErrorActionPreference = "Stop"
$workspacePath = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$VersionProps = if ([string]::IsNullOrWhiteSpace($VersionProps)) { Join-Path $workspacePath "Directory.Build.props" } else { $VersionProps }
$resolvedOutputRoot = if ([System.IO.Path]::IsPathRooted($OutputRoot)) { [System.IO.Path]::GetFullPath($OutputRoot) } else { [System.IO.Path]::GetFullPath((Join-Path $workspacePath $OutputRoot)) }

if ($StoreSubmission) {
    foreach ($required in @("PackageName", "Publisher", "PublisherDisplayName")) {
        if (-not $PSBoundParameters.ContainsKey($required)) { throw "Store 제출에는 -$required Partner Center 값이 필요합니다." }
    }
    if ($PackageName -eq "PCBridge.Development" -or $Publisher -eq "CN=PCBridgeDevelopment") {
        throw "개발용 package identity는 Store 제출에 사용할 수 없습니다."
    }
}
if ($PackageName -notmatch '^[A-Za-z0-9.-]{3,50}$') { throw "PackageName 형식이 올바르지 않습니다." }
if ($Publisher -notmatch '^CN=.+') { throw "Publisher는 Partner Center의 CN 값이어야 합니다." }

[xml]$versionDocument = Get-Content -LiteralPath $VersionProps -Raw
$productNode = $versionDocument.SelectSingleNode("/Project/PropertyGroup/PcBridgeVersion")
$productVersion = if ($null -eq $productNode) { $null } else { $productNode.InnerText.Trim() }
if ($productVersion -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') { throw "PcBridgeVersion이 올바르지 않습니다." }
$productVersionParts = $productVersion.Split('.') | ForEach-Object { [int]$_ }
if (($productVersionParts | Where-Object { $_ -gt 65535 }).Count -gt 0) {
    throw "MSIX 버전의 각 숫자는 65535 이하여야 합니다: $productVersion"
}
$packageVersion = "$productVersion.$StoreRevision"

$stage = Join-Path $resolvedOutputRoot ".pcbridge-store-stage"
$publish = Join-Path $resolvedOutputRoot ".pcbridge-store-publish"
$msix = Join-Path $resolvedOutputRoot "PCBridge.msix"
New-Item -ItemType Directory -Path $resolvedOutputRoot -Force | Out-Null
foreach ($path in @($stage, $publish)) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
    New-Item -ItemType Directory -Path $path | Out-Null
}

if ([string]::IsNullOrWhiteSpace($PublishedClientDirectory)) {
    dotnet publish (Join-Path $workspacePath "src\PcBridge.Client\PcBridge.Client.csproj") -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -p:PcBridgeDistribution=Installed -o $publish
    if ($LASTEXITCODE -ne 0) { throw "Store 클라이언트 게시에 실패했습니다." }
    $PublishedClientDirectory = $publish
}
$resolvedPublished = [System.IO.Path]::GetFullPath($PublishedClientDirectory)
foreach ($required in @("PCBridge.exe", "P2pAssets\PEERJS-LICENSE.txt")) {
    if (-not (Test-Path -LiteralPath (Join-Path $resolvedPublished $required) -PathType Leaf)) { throw "Store 필수 파일이 없습니다: $required" }
}
Get-ChildItem -LiteralPath $resolvedPublished -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $stage -Recurse -Force }
Copy-Item -LiteralPath (Join-Path $workspacePath "installer\PcBridge.StorePackage\Assets") -Destination (Join-Path $stage "Assets") -Recurse -Force

$template = Get-Content -LiteralPath (Join-Path $workspacePath "installer\PcBridge.StorePackage\AppxManifest.template.xml") -Raw
$manifest = $template.Replace("__PACKAGE_NAME__", [System.Security.SecurityElement]::Escape($PackageName)).Replace("__PUBLISHER__", [System.Security.SecurityElement]::Escape($Publisher)).Replace("__PUBLISHER_DISPLAY_NAME__", [System.Security.SecurityElement]::Escape($PublisherDisplayName)).Replace("__VERSION__", $packageVersion)
Set-Content -LiteralPath (Join-Path $stage "AppxManifest.xml") -Value $manifest -Encoding utf8

if ([string]::IsNullOrWhiteSpace($MakeAppxPath)) {
    $MakeAppxPath = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\App Certification Kit\makeappx.exe"
}
if (-not (Test-Path -LiteralPath $MakeAppxPath -PathType Leaf)) { throw "MakeAppx를 찾을 수 없습니다: $MakeAppxPath" }
if (Test-Path -LiteralPath $msix) { Remove-Item -LiteralPath $msix -Force }
& $MakeAppxPath pack /d $stage /p $msix /o
if (($null -ne $LASTEXITCODE -and $LASTEXITCODE -ne 0) -or -not (Test-Path -LiteralPath $msix -PathType Leaf)) { throw "MSIX 패키징에 실패했습니다." }

if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
    $sign = @{ Path = $msix; CertificatePath = $CertificatePath; CertificatePasswordEnvironmentVariable = $CertificatePasswordEnvironmentVariable; TimestampUrl = $TimestampUrl }
    if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) { $sign.SignToolPath = $SignToolPath }
    & (Join-Path $PSScriptRoot "sign-artifact.ps1") @sign
}
$hashStream = [System.IO.File]::OpenRead($msix)
try {
    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    try { $hash = ([System.BitConverter]::ToString($sha256.ComputeHash($hashStream))).Replace("-", "").ToLowerInvariant() }
    finally { $sha256.Dispose() }
}
finally { $hashStream.Dispose() }
Set-Content -LiteralPath "$msix.sha256" -Value "$hash  PCBridge.msix" -NoNewline
Write-Host "Store MSIX 게시 완료: $msix · $packageVersion"

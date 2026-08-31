[CmdletBinding()]
param(
    [string]$WorkspaceRoot,
    [string]$VersionProps,
    [string]$OutputPath
)

$ErrorActionPreference = "Stop"
$WorkspaceRoot = if ([string]::IsNullOrWhiteSpace($WorkspaceRoot)) {
    [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
} else { [System.IO.Path]::GetFullPath($WorkspaceRoot) }
$VersionProps = if ([string]::IsNullOrWhiteSpace($VersionProps)) {
    Join-Path $WorkspaceRoot "Directory.Build.props"
} else { [System.IO.Path]::GetFullPath($VersionProps) }
$OutputPath = if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    Join-Path $WorkspaceRoot "artifacts\PCBridge.sbom.cdx.json"
} elseif ([System.IO.Path]::IsPathRooted($OutputPath)) {
    [System.IO.Path]::GetFullPath($OutputPath)
} else { [System.IO.Path]::GetFullPath((Join-Path $WorkspaceRoot $OutputPath)) }

if (-not (Test-Path -LiteralPath $VersionProps -PathType Leaf)) {
    throw "Version properties file is missing: $VersionProps"
}

[xml]$versionDocument = Get-Content -LiteralPath $VersionProps -Raw
$versionNode = $versionDocument.SelectSingleNode("/Project/PropertyGroup/PcBridgeVersion")
if ($null -eq $versionNode) { throw "PcBridgeVersion is missing." }
$version = $versionNode.InnerText.Trim()

$assetFiles = @(Get-ChildItem -LiteralPath (Join-Path $WorkspaceRoot "src") -Recurse -Filter "project.assets.json" -File)
if ($assetFiles.Count -eq 0) {
    throw "No restored project.assets.json files were found. Run dotnet restore first."
}

$packages = @{}
foreach ($assetFile in $assetFiles) {
    $assets = Get-Content -LiteralPath $assetFile.FullName -Raw | ConvertFrom-Json
    foreach ($library in $assets.libraries.PSObject.Properties) {
        if ($library.Value.type -ne "package") { continue }
        $separator = $library.Name.LastIndexOf('/')
        if ($separator -le 0) { continue }
        $name = $library.Name.Substring(0, $separator)
        $packageVersion = $library.Name.Substring($separator + 1)
        $key = "$name/$packageVersion".ToLowerInvariant()
        if (-not $packages.ContainsKey($key)) {
            $packages[$key] = [ordered]@{
                type = "library"
                name = $name
                version = $packageVersion
                purl = "pkg:nuget/$([System.Uri]::EscapeDataString($name))@$([System.Uri]::EscapeDataString($packageVersion))"
            }
        }
    }
}

$components = @($packages.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Value })
$bom = [ordered]@{
    bomFormat = "CycloneDX"
    specVersion = "1.5"
    serialNumber = "urn:uuid:$([System.Guid]::NewGuid())"
    version = 1
    metadata = [ordered]@{
        timestamp = [System.DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ")
        component = [ordered]@{
            type = "application"
            name = "PC Bridge"
            version = $version
            bomRef = "pkg:generic/pc-bridge@$version"
        }
    }
    components = $components
}

$directory = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($directory)) {
    [System.IO.Directory]::CreateDirectory($directory) | Out-Null
}
$json = $bom | ConvertTo-Json -Depth 10
[System.IO.File]::WriteAllText(
    $OutputPath,
    $json + [System.Environment]::NewLine,
    [System.Text.UTF8Encoding]::new($false))

Write-Output $OutputPath

[CmdletBinding()]
param(
    [string]$OutputRoot = "artifacts",
    [string]$CertificatePath,
    [string]$CertificatePasswordEnvironmentVariable = "PCBRIDGE_SIGNING_PASSWORD",
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [string]$SignToolPath
)

$ErrorActionPreference = "Stop"
$workspacePath = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$resolvedOutputRoot = if ([System.IO.Path]::IsPathRooted($OutputRoot)) {
    [System.IO.Path]::GetFullPath($OutputRoot)
} else {
    [System.IO.Path]::GetFullPath((Join-Path $workspacePath $OutputRoot))
}
$artifactsPrefix = $resolvedOutputRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar

function Assert-ArtifactChild([string]$Path) {
    $resolvedPath = [System.IO.Path]::GetFullPath($Path)
    if (-not $resolvedPath.StartsWith($artifactsPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "게시 경로는 artifacts 폴더 내부여야 합니다: $resolvedPath"
    }
}

$installedOutput = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot "PCBridge-Installed"))
$publishWorking = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot ".pcbridge-installed-publish-working"))
$wixOutput = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot ".pcbridge-wix-output"))
$msiOutput = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot "PCBridge-Setup.msi"))
$manualName = [string]::Concat([char[]](0xC0AC, 0xC6A9, 0xC124, 0xBA85, 0xC11C)) + ".md"
$downloadName = [string]::Concat([char[]](0xB2E4, 0xC6B4, 0xB85C, 0xB4DC))
$downloadSegmentPattern = [regex]::Escape($downloadName)

foreach ($path in @($installedOutput, $publishWorking, $wixOutput, $msiOutput)) {
    Assert-ArtifactChild $path
}

foreach ($workingPath in @($publishWorking, $wixOutput)) {
    if (Test-Path -LiteralPath $workingPath) {
        Remove-Item -LiteralPath $workingPath -Recurse -Force
    }
    New-Item -ItemType Directory -Path $workingPath | Out-Null
}

try {
    dotnet publish (Join-Path $workspacePath "src/PcBridge.Client/PcBridge.Client.csproj") `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -p:PcBridgeDistribution=Installed `
        -o $publishWorking
    if ($LASTEXITCODE -ne 0) { throw "설치형 클라이언트 게시에 실패했습니다." }

    Copy-Item -LiteralPath (Join-Path $workspacePath "README.md") -Destination (Join-Path $publishWorking $manualName) -Force

    $requiredFiles = @(
        "PCBridge.exe",
        "Microsoft.Web.WebView2.Core.xml",
        "Microsoft.Web.WebView2.WinForms.xml",
        "Microsoft.Web.WebView2.Wpf.xml",
        $manualName,
        "P2pAssets\PEERJS-LICENSE.txt"
    )
    foreach ($relativePath in $requiredFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $publishWorking $relativePath) -PathType Leaf)) {
            throw "설치형 필수 파일이 게시되지 않았습니다: $relativePath"
        }
    }
    foreach ($embeddedAssetName in @("engine.html", "peerjs.min.js")) {
        if (Test-Path -LiteralPath (Join-Path $publishWorking "P2pAssets\$embeddedAssetName")) {
            throw "P2P 실행 자산은 변조 방지를 위해 PCBridge.exe에 내장되어야 합니다: $embeddedAssetName"
        }
    }
    if (Get-ChildItem -LiteralPath $publishWorking -Recurse -Force | Where-Object {
        $_.FullName -match "[\\/](\.pcbridge|$downloadSegmentPattern|temp|logs)([\\/]|$)" -or
        $_.Name -in @("PcBridge.Server.exe", "PCBridge.Relay.exe")
    }) {
        throw "설치형 게시물에 사용자 데이터 또는 서버 파일이 포함됐습니다."
    }

    $signParameters = $null
    if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
        $signParameters = @{
            CertificatePath = $CertificatePath
            CertificatePasswordEnvironmentVariable = $CertificatePasswordEnvironmentVariable
            TimestampUrl = $TimestampUrl
        }
        if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
            $signParameters.SignToolPath = $SignToolPath
        }
        & (Join-Path $PSScriptRoot "sign-artifact.ps1") @signParameters -Path (Join-Path $publishWorking "PCBridge.exe")
    }
    else {
        Write-Host "서명 상태: 서명 안 함 · 로컬 개발 빌드"
    }

    dotnet build (Join-Path $workspacePath "installer/PcBridge.Installer/PcBridge.Installer.wixproj") `
        -c Release `
        -p:PublishDir=$publishWorking `
        -p:OutputPath=$wixOutput
    if ($LASTEXITCODE -ne 0) { throw "WiX MSI 빌드에 실패했습니다." }

    $builtMsi = Get-ChildItem -LiteralPath $wixOutput -Recurse -Filter "PCBridge-Setup.msi" -File | Select-Object -First 1
    if ($null -eq $builtMsi) { throw "빌드된 MSI를 찾을 수 없습니다." }
    Copy-Item -LiteralPath $builtMsi.FullName -Destination $msiOutput -Force
    if ($null -ne $signParameters) {
        & (Join-Path $PSScriptRoot "sign-artifact.ps1") @signParameters -Path $msiOutput
    }

    $windowsInstaller = New-Object -ComObject WindowsInstaller.Installer
    $database = $windowsInstaller.GetType().InvokeMember(
        "OpenDatabase",
        "InvokeMethod",
        $null,
        $windowsInstaller,
        @($msiOutput, 0))
    $view = $database.GetType().InvokeMember(
        "OpenView",
        "InvokeMethod",
        $null,
        $database,
        @("SELECT `Value` FROM `Property` WHERE `Property`='ProductName'"))
    $view.GetType().InvokeMember("Execute", "InvokeMethod", $null, $view, $null) | Out-Null
    $record = $view.GetType().InvokeMember("Fetch", "InvokeMethod", $null, $view, $null)
    $productName = $record.GetType().InvokeMember("StringData", "GetProperty", $null, $record, 1)
    if ($productName -ne "PC Bridge") { throw "MSI ProductName 검증에 실패했습니다: $productName" }

    if (Test-Path -LiteralPath $installedOutput) {
        Remove-Item -LiteralPath $installedOutput -Recurse -Force
    }
    New-Item -ItemType Directory -Path $installedOutput | Out-Null
    Get-ChildItem -LiteralPath $publishWorking -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $installedOutput -Recurse -Force
    }

    Write-Host "설치형 게시 완료"
    Write-Host "  설치 파일: $msiOutput"
    Write-Host "  설치형 클라이언트: $installedOutput"
    Write-Host "  사용자 인증정보 및 다운로드: MSI에 포함되지 않음"
}
finally {
    foreach ($workingPath in @($publishWorking, $wixOutput)) {
        if (Test-Path -LiteralPath $workingPath) {
            Remove-Item -LiteralPath $workingPath -Recurse -Force
        }
    }
}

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

function Assert-WorkspaceChild([string]$Path) {
    $resolvedPath = [System.IO.Path]::GetFullPath($Path)
    $prefix = $workspacePath.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
    if (-not $resolvedPath.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "게시 경로는 작업 폴더 내부여야 합니다: $resolvedPath"
    }
}

$clientOutput = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot "PCBridge-Portable"))
$publishWorking = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot ".pcbridge-publish-working"))
$zipOutput = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot "PCBridge-Portable.zip"))
$zipWorking = [System.IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot ".PCBridge-Portable.new.zip"))
$manualName = [string]::Concat([char[]](0xC0AC, 0xC6A9, 0xC124, 0xBA85, 0xC11C)) + ".md"
$downloadName = [string]::Concat([char[]](0xB2E4, 0xC6B4, 0xB85C, 0xB4DC))
$downloadSegmentPattern = [regex]::Escape($downloadName)
Assert-WorkspaceChild $clientOutput
Assert-WorkspaceChild $publishWorking
Assert-WorkspaceChild $zipOutput
Assert-WorkspaceChild $zipWorking

if (Test-Path -LiteralPath $publishWorking) {
    Remove-Item -LiteralPath $publishWorking -Recurse -Force
}
New-Item -ItemType Directory -Path $publishWorking | Out-Null

try {
    dotnet publish (Join-Path $workspacePath "src/PcBridge.Client/PcBridge.Client.csproj") `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -p:PcBridgeDistribution=Portable `
        -o $publishWorking
    if ($LASTEXITCODE -ne 0) { throw "클라이언트 게시에 실패했습니다." }

    Copy-Item -LiteralPath (Join-Path $workspacePath "README.md") -Destination (Join-Path $publishWorking $manualName) -Force

    foreach ($requiredPath in @(
        (Join-Path $publishWorking "PCBridge.exe"),
        (Join-Path $publishWorking "P2pAssets\PEERJS-LICENSE.txt")
    )) {
        if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
            throw "필수 포터블 파일이 게시되지 않았습니다: $requiredPath"
        }
    }
    foreach ($embeddedAssetName in @("engine.html", "peerjs.min.js")) {
        if (Test-Path -LiteralPath (Join-Path $publishWorking "P2pAssets\$embeddedAssetName")) {
            throw "P2P 실행 자산은 변조 방지를 위해 PCBridge.exe에 내장되어야 합니다: $embeddedAssetName"
        }
    }
    $forbiddenExecutables = @("PCBridge.Relay.exe", "PcBridge.Server.exe")
    foreach ($forbiddenName in $forbiddenExecutables) {
        if (Test-Path -LiteralPath (Join-Path $publishWorking $forbiddenName)) {
            throw "포터블 게시물에 사용하지 않는 서버 실행 파일이 포함됐습니다: $forbiddenName"
        }
    }

    $publishedExecutable = Join-Path $publishWorking "PCBridge.exe"
    if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
        $signParameters = @{
            Path = $publishedExecutable
            CertificatePath = $CertificatePath
            CertificatePasswordEnvironmentVariable = $CertificatePasswordEnvironmentVariable
            TimestampUrl = $TimestampUrl
        }
        if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) {
            $signParameters.SignToolPath = $SignToolPath
        }
        & (Join-Path $PSScriptRoot "sign-artifact.ps1") @signParameters
    }
    else {
        Write-Host "서명 상태: 서명 안 함 · 로컬 개발 빌드"
    }

    if (Test-Path -LiteralPath $zipWorking) {
        Remove-Item -LiteralPath $zipWorking -Force
    }
    Compress-Archive -Path (Join-Path $publishWorking "*") -DestinationPath $zipWorking -CompressionLevel Optimal
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($zipWorking)
    try {
        $entryNames = @($zip.Entries | ForEach-Object { $_.FullName.Replace("\", "/") })
        if ($entryNames | Where-Object { $_ -match "(^|/)\.pcbridge(/|$)" -or $_ -match "(^|/)$downloadSegmentPattern(/|$)" }) {
            throw "포터블 ZIP에 PC별 인증정보 또는 다운로드 파일이 포함됐습니다."
        }
        $zipExecutables = @($entryNames | Where-Object { $_.EndsWith(".exe", [System.StringComparison]::OrdinalIgnoreCase) })
        if ($zipExecutables.Count -ne 1 -or -not $zipExecutables[0].EndsWith("PCBridge.exe", [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "포터블 ZIP에는 PCBridge.exe 하나만 포함되어야 합니다."
        }
    }
    finally {
        $zip.Dispose()
    }
    Move-Item -LiteralPath $zipWorking -Destination $zipOutput -Force

    New-Item -ItemType Directory -Path $clientOutput -Force | Out-Null
    Get-ChildItem -LiteralPath $publishWorking -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $clientOutput -Recurse -Force
    }

    foreach ($forbiddenName in $forbiddenExecutables) {
        $obsoleteServer = [System.IO.Path]::GetFullPath((Join-Path $clientOutput $forbiddenName))
        if (Test-Path -LiteralPath $obsoleteServer) {
            Remove-Item -LiteralPath $obsoleteServer -Force
        }
    }

    if (-not (Test-Path -LiteralPath (Join-Path $clientOutput "PCBridge.exe") -PathType Leaf)) {
        throw "최종 포터블 실행 파일을 찾을 수 없습니다."
    }
    foreach ($forbiddenName in $forbiddenExecutables) {
        if (Test-Path -LiteralPath (Join-Path $clientOutput $forbiddenName)) {
            throw "최종 포터블 폴더에 서버 실행 파일이 남아 있습니다: $forbiddenName"
        }
    }

    Write-Host "게시 완료"
    Write-Host "  포터블 클라이언트: $clientOutput"
    Write-Host "  새 PC용 ZIP: $zipOutput"
    Write-Host "  기존 .pcbridge 및 다운로드 폴더: 보존"
}
finally {
    if (Test-Path -LiteralPath $publishWorking) {
        Remove-Item -LiteralPath $publishWorking -Recurse -Force
    }
    if (Test-Path -LiteralPath $zipWorking) {
        Remove-Item -LiteralPath $zipWorking -Force
    }
}

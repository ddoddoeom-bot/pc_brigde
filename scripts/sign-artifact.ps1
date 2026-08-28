[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,
    [Parameter(Mandatory = $true)]
    [string]$CertificatePath,
    [string]$CertificatePasswordEnvironmentVariable = "PCBRIDGE_SIGNING_PASSWORD",
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [string]$SignToolPath,
    [switch]$AllowUntrustedCertificate
)

$ErrorActionPreference = "Stop"
$resolvedPath = [System.IO.Path]::GetFullPath($Path)
$resolvedCertificatePath = [System.IO.Path]::GetFullPath($CertificatePath)
if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
    throw "서명할 파일을 찾을 수 없습니다: $resolvedPath"
}
if (-not (Test-Path -LiteralPath $resolvedCertificatePath -PathType Leaf)) {
    throw "코드 서명 인증서를 찾을 수 없습니다: $resolvedCertificatePath"
}
if ([string]::IsNullOrWhiteSpace($CertificatePasswordEnvironmentVariable)) {
    throw "인증서 비밀번호 환경 변수 이름이 필요합니다."
}
$password = [Environment]::GetEnvironmentVariable($CertificatePasswordEnvironmentVariable)
if ($null -eq $password) {
    throw "코드 서명 인증서 비밀번호 환경 변수가 설정되지 않았습니다: $CertificatePasswordEnvironmentVariable"
}

if ([string]::IsNullOrWhiteSpace($SignToolPath)) {
    $kitsRoot = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    $candidate = Get-ChildItem -LiteralPath $kitsRoot -Directory -ErrorAction SilentlyContinue |
        Sort-Object { try { [version]$_.Name } catch { [version]"0.0" } } -Descending |
        ForEach-Object { Join-Path $_.FullName "x64\signtool.exe" } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
    if ($null -eq $candidate) {
        throw "Windows SDK SignTool을 찾을 수 없습니다. -SignToolPath를 지정하세요."
    }
    $SignToolPath = $candidate
}
$resolvedSignToolPath = [System.IO.Path]::GetFullPath($SignToolPath)
if (-not (Test-Path -LiteralPath $resolvedSignToolPath -PathType Leaf)) {
    throw "SignTool을 찾을 수 없습니다: $resolvedSignToolPath"
}

$certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2
try {
    $flags = [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet
    $certificate.Import($resolvedCertificatePath, $password, $flags)
    if (-not $certificate.HasPrivateKey) {
        throw "코드 서명 인증서에 개인 키가 없습니다."
    }
    $codeSigningOid = "1.3.6.1.5.5.7.3.3"
    $hasCodeSigningUsage = $false
    foreach ($extension in $certificate.Extensions) {
        if ($extension.Oid.Value -eq "2.5.29.37") {
            $enhancedUsage = [System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]$extension
            foreach ($usage in $enhancedUsage.EnhancedKeyUsages) {
                if ($usage.Value -eq $codeSigningOid) {
                    $hasCodeSigningUsage = $true
                    break
                }
            }
        }
        if ($hasCodeSigningUsage) { break }
    }
    if (-not $hasCodeSigningUsage) {
        throw "코드 서명 용도로 발급된 인증서가 아닙니다."
    }

    $signArguments = @(
        "sign", "/fd", "SHA256",
        "/f", $resolvedCertificatePath,
        "/p", $password
    )
    if (-not [string]::IsNullOrWhiteSpace($TimestampUrl)) {
        $signArguments += @("/tr", $TimestampUrl, "/td", "SHA256")
    }
    $signArguments += $resolvedPath
    & $resolvedSignToolPath $signArguments | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "SignTool이 Authenticode 서명을 만들지 못했습니다. 종료 코드: $LASTEXITCODE"
    }

    $signedCertificate = [System.Security.Cryptography.X509Certificates.X509Certificate]::CreateFromSignedFile($resolvedPath)
    try {
        $signedCertificate2 = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($signedCertificate)
        try {
            if ($signedCertificate2.Thumbprint -ne $certificate.Thumbprint) {
                throw "서명 인증서가 요청한 인증서와 일치하지 않습니다."
            }
        }
        finally {
            $signedCertificate2.Dispose()
        }
    }
    finally {
        $signedCertificate.Dispose()
    }

    if (-not $AllowUntrustedCertificate) {
        & $resolvedSignToolPath verify /pa /all $resolvedPath | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "Authenticode 신뢰 체인 검증에 실패했습니다. 종료 코드: $LASTEXITCODE"
        }
    }
    Write-Host "서명 완료 · $resolvedPath · SHA-256 · $($certificate.Thumbprint)"
}
finally {
    $certificate.Dispose()
    $password = $null
}

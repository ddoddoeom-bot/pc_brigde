[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$LeftDirectory,

    [Parameter(Mandatory = $true)]
    [string]$RightDirectory
)

$ErrorActionPreference = "Stop"
$workspacePath = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$workspacePrefix = $workspacePath.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar

function Resolve-TestExecutable([string]$Directory) {
    $resolvedDirectory = [System.IO.Path]::GetFullPath($Directory)
    if (-not $resolvedDirectory.StartsWith($workspacePrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "테스트 폴더는 작업 폴더 내부여야 합니다: $resolvedDirectory"
    }

    $executable = [System.IO.Path]::GetFullPath((Join-Path $resolvedDirectory "PCBridge.exe"))
    if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
        throw "PCBridge.exe를 찾을 수 없습니다: $executable"
    }
    return $executable
}

$leftExecutable = Resolve-TestExecutable $LeftDirectory
$rightExecutable = Resolve-TestExecutable $RightDirectory
if ($leftExecutable.Equals($rightExecutable, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "서로 다른 두 포터블 폴더를 지정하세요."
}

$leftProcess = Start-Process -FilePath $leftExecutable -WorkingDirectory ([System.IO.Path]::GetDirectoryName($leftExecutable)) -PassThru
$rightProcess = Start-Process -FilePath $rightExecutable -WorkingDirectory ([System.IO.Path]::GetDirectoryName($rightExecutable)) -PassThru

[pscustomobject]@{ Side = "Left"; ProcessId = $leftProcess.Id; Path = $leftExecutable }
[pscustomobject]@{ Side = "Right"; ProcessId = $rightProcess.Id; Path = $rightExecutable }

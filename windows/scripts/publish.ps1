param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',
    [switch]$FrameworkDependent
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$output = Join-Path $root "dist/SSHeer-$Runtime"
if (Test-Path $output) { Remove-Item $output -Recurse -Force }

$arguments = @(
    'publish', 'src/SSHeer/SSHeer.csproj',
    '-c', 'Release',
    '-r', $Runtime,
    '-o', $output,
    '--nologo',
    '-p:DebugType=None',
    '-p:DebugSymbols=false'
)

if ($FrameworkDependent) {
    $arguments += '--self-contained', 'false'
} else {
    $arguments += '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true'
}

Write-Host "Publishing ($Runtime)..."
dotnet @arguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$exe = Join-Path $output 'SSHeer.exe'
if (-not (Test-Path $exe)) {
    Write-Error "Expected $exe to exist after publishing."
    exit 1
}
Write-Host "Published: $exe"

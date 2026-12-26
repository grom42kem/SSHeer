param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

Write-Host "Building SSHeer ($Configuration)..."
dotnet build SSHeer.sln -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $SkipTests) {
    Write-Host 'Running tests...'
    dotnet run --project tests/SSHeer.Tests/SSHeer.Tests.csproj -c $Configuration --no-build --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$exe = Join-Path $root "src/SSHeer/bin/$Configuration/net8.0-windows/SSHeer.exe"
Write-Host "Built: $exe"

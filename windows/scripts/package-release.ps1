param(
    [string]$Version = '1.0.0',
    [string]$FileVersion = '1.0.0.1',
    [ValidateSet('win-x64')]
    [string]$Runtime = 'win-x64',
    [switch]$SkipBuild,
    [string]$NsisVersion = '3.10',
    [string]$NsisExe
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$root = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent $root
Set-Location $root

$dist = Join-Path $root 'dist'
$exe = Join-Path $dist "SSHeer-$Runtime\SSHeer.exe"
$portableName = "SSHeer-$Version-portable"
$portableDir = Join-Path $dist $portableName
$portableZip = Join-Path $dist "SSHeer-$Version-$Runtime-portable.zip"
$setupExe = Join-Path $dist "SSHeer-$Version-$Runtime-setup.exe"
$installerDir = Join-Path $root 'installer'
$installerScript = Join-Path $installerDir 'SSHeer.nsi'
$licensePath = Join-Path $installerDir 'LICENSE.txt'
$distributionReadme = Join-Path $root 'README_DISTRIBUTION.txt'

function Write-Step([string]$Message) {
    Write-Host ''
    Write-Host "== $Message" -ForegroundColor Cyan
}

function Get-NsisCompiler {
    if ($NsisExe) {
        if (-not (Test-Path $NsisExe)) { throw "NSIS compiler not found: $NsisExe" }
        return $NsisExe
    }

    $toolsDir = Join-Path $root '.tools'
    $candidate = Join-Path $toolsDir "nsis-$NsisVersion\makensis.exe"
    if (Test-Path $candidate) { return $candidate }

    Write-Step "Downloading NSIS $NsisVersion"
    New-Item -ItemType Directory -Force -Path $toolsDir | Out-Null
    $archive = Join-Path $toolsDir "nsis-$NsisVersion.zip"

    function Test-ZipArchive([string]$Path) {
        if (-not (Test-Path $Path)) { return $false }
        $signature = [System.IO.File]::ReadAllBytes($Path)
        return $signature.Length -ge 4 -and $signature[0] -eq 0x50 -and
            $signature[1] -eq 0x4B -and $signature[2] -eq 0x03 -and $signature[3] -eq 0x04
    }

    if (-not (Test-ZipArchive $archive)) {
        if (Test-Path $archive) { Remove-Item $archive -Force }
        $url = "https://sourceforge.net/projects/nsis/files/NSIS%203/$NsisVersion/nsis-$NsisVersion.zip/download"
        $curl = Get-Command 'curl.exe' -ErrorAction SilentlyContinue
        if ($curl) {
            & $curl.Source -sS -L --fail --retry 2 -o $archive $url
            if ($LASTEXITCODE -ne 0) { throw "Could not download NSIS $NsisVersion." }
        }
        else {
            Invoke-WebRequest -Uri $url -OutFile $archive -UseBasicParsing
        }
        if (-not (Test-ZipArchive $archive)) {
            Remove-Item $archive -Force -ErrorAction SilentlyContinue
            throw "The NSIS download was not a valid ZIP archive."
        }
    }

    Expand-Archive -Path $archive -DestinationPath $toolsDir -Force
    if (-not (Test-Path $candidate)) {
        throw "NSIS was downloaded, but $candidate was not found."
    }
    return $candidate
}

if (-not $SkipBuild) {
    Write-Step 'Building Release and running tests'
    & (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Step "Publishing self-contained $Runtime executable"
    & (Join-Path $PSScriptRoot 'publish.ps1') -Runtime $Runtime
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if (-not (Test-Path $exe)) { throw "Published executable not found: $exe" }
foreach ($required in @($installerScript, $licensePath, $distributionReadme,
        (Join-Path $repo 'LICENSE'), (Join-Path $repo 'LICENSE_RU.md'))) {
    if (-not (Test-Path $required)) { throw "Required file not found: $required" }
}

$licenseBytes = [System.IO.File]::ReadAllBytes($licensePath)
if ($licenseBytes.Length -lt 3 -or $licenseBytes[0] -ne 0xEF -or $licenseBytes[1] -ne 0xBB -or $licenseBytes[2] -ne 0xBF) {
    throw "installer/LICENSE.txt must be UTF-8 with BOM (NSIS license-page requirement)."
}

#-----------------------------------------------------------------------------
# Portable ZIP

Write-Step "Packing portable archive ($portableName)"
if (Test-Path $portableDir) { Remove-Item $portableDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $portableDir | Out-Null
Copy-Item $exe (Join-Path $portableDir 'SSHeer.exe')
Copy-Item $licensePath (Join-Path $portableDir 'LICENSE.txt')
Copy-Item $distributionReadme (Join-Path $portableDir 'README.txt')

if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
Compress-Archive -Path $portableDir -DestinationPath $portableZip -CompressionLevel Optimal -Force

#-----------------------------------------------------------------------------
# NSIS installer

$makensis = Get-NsisCompiler
Write-Step 'Compiling installer'
if (Test-Path $setupExe) { Remove-Item $setupExe -Force }
Push-Location $installerDir
try {
    & $makensis /INPUTCHARSET UTF8 "/DVERSION=$Version" "/DVERSION4=$FileVersion" $installerScript
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}
if (-not (Test-Path $setupExe)) { throw "Installer was not created: $setupExe" }

#-----------------------------------------------------------------------------
# Checksums and summary

Write-Step 'Writing SHA256SUMS.txt'
$assets = @($portableZip, $setupExe)
$lines = foreach ($asset in $assets) {
    $hash = (Get-FileHash -Algorithm SHA256 -Path $asset).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $asset -Leaf)"
}
$checksumPath = Join-Path $dist 'SHA256SUMS.txt'
$lines | Set-Content -Path $checksumPath -Encoding ascii

Write-Step 'Release artifacts'
foreach ($asset in @($portableZip, $setupExe, $checksumPath)) {
    $item = Get-Item $asset
    Write-Host ("{0}  ({1:N1} MB)" -f $item.FullName, ($item.Length / 1MB))
}
Write-Host ''
Get-Content $checksumPath

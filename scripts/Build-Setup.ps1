[CmdletBinding()]
param(
    [switch]$SkipPublish
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $PSScriptRoot
$PublishDir = Join-Path $Root 'dist\DeskRealm'
$OutputDir = Join-Path $Root 'artifacts\release'
$SetupScript = Join-Path $PSScriptRoot 'DeskRealm-Setup.iss'
$Version = (Get-Content -LiteralPath (Join-Path $Root 'VERSION.txt') -Raw -Encoding UTF8).Trim()

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Invalid release version: '$Version'"
}

if (-not $SkipPublish) {
    & (Join-Path $PSScriptRoot 'Build-Release.ps1')
}

$ApplicationExe = Join-Path $PublishDir 'DeskRealm.App.exe'
if (-not (Test-Path -LiteralPath $ApplicationExe -PathType Leaf)) {
    throw "Published DeskRealm executable is missing: $ApplicationExe"
}

if (-not (Test-Path -LiteralPath $SetupScript -PathType Leaf)) {
    throw "Inno Setup script is missing: $SetupScript"
}

$ProgramFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
$Compiler = $null
$CompilerCommand = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
if ($CompilerCommand) {
    $Compiler = $CompilerCommand.Source
}

if ([string]::IsNullOrWhiteSpace($Compiler)) {
    $Candidates = @(
        (Join-Path $ProgramFilesX86 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Inno Setup 6\ISCC.exe')
    )

    foreach ($RegistryPath in @(
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
        'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
        'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1'
    )) {
        $Entry = Get-ItemProperty -LiteralPath $RegistryPath -ErrorAction SilentlyContinue
        if ($Entry -and -not [string]::IsNullOrWhiteSpace($Entry.InstallLocation)) {
            $Candidates += Join-Path $Entry.InstallLocation 'ISCC.exe'
        }
    }

    foreach ($Candidate in $Candidates) {
        if (-not [string]::IsNullOrWhiteSpace($Candidate) -and (Test-Path -LiteralPath $Candidate -PathType Leaf)) {
            $Compiler = $Candidate
            break
        }
    }
}

if ([string]::IsNullOrWhiteSpace($Compiler) -or -not (Test-Path -LiteralPath $Compiler -PathType Leaf)) {
    throw 'Inno Setup 6 compiler (ISCC.exe) was not found. Install Inno Setup 6, then run Build-Setup.ps1 again.'
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$SetupExe = Join-Path $OutputDir 'DeskRealm-Setup.exe'
$ChecksumFile = Join-Path $OutputDir 'SHA256SUMS.txt'

# Remove stale outputs before compiling. A failed build must never leave an old
# Setup.exe that could be mistaken for the current release.
foreach ($StaleFile in @($SetupExe, $ChecksumFile)) {
    if (Test-Path -LiteralPath $StaleFile) {
        Remove-Item -LiteralPath $StaleFile -Force
    }
}

Write-Host "Building DeskRealm $Version with Inno Setup: $Compiler" -ForegroundColor Cyan
& $Compiler "/DAppVersion=$Version" "/DPublishDir=$PublishDir" "/DOutputDir=$OutputDir" $SetupScript
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path -LiteralPath $SetupExe -PathType Leaf)) {
    throw "Setup build completed without the expected executable: $SetupExe"
}

$SetupInfo = Get-Item -LiteralPath $SetupExe
if ($SetupInfo.Length -lt 10000000) {
    throw "Setup build validation failed. Installer is unexpectedly small: $($SetupInfo.Length) bytes."
}

$Hash = (Get-FileHash -LiteralPath $SetupExe -Algorithm SHA256).Hash.ToLowerInvariant()
"$Hash  DeskRealm-Setup.exe" | Set-Content -LiteralPath $ChecksumFile -Encoding ASCII

$VerifiedHash = (Get-FileHash -LiteralPath $SetupExe -Algorithm SHA256).Hash.ToLowerInvariant()
$ManifestLine = Get-Content -LiteralPath $ChecksumFile -Raw -Encoding ASCII
if ($ManifestLine -notmatch [regex]::Escape($VerifiedHash)) {
    throw 'SHA-256 manifest verification failed.'
}

Write-Host "DeskRealm $Version Setup created: $SetupExe" -ForegroundColor Green
Write-Host "Installer size: $($SetupInfo.Length) bytes"
Write-Host "SHA-256: $Hash"

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
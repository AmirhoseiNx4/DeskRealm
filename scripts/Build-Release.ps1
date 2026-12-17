[CmdletBinding()]
param(
    [switch]$SkipClean
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root 'src\DeskRealm.App\DeskRealm.App.csproj'
$Dist = Join-Path $Root 'dist\DeskRealm'
$Runtime = 'win-x64'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'dotnet SDK was not found. Install the SDK selected by global.json, then run this script again.'
}

if (-not (Test-Path -LiteralPath $Project)) {
    throw "DeskRealm project file was not found: $Project"
}

if (-not $SkipClean) {
    & (Join-Path $PSScriptRoot 'Clean-DeskRealm.ps1') -All
}

& dotnet restore $Project --runtime $Runtime
if ($LASTEXITCODE -ne 0) {
    throw "dotnet restore failed with exit code $LASTEXITCODE."
}

& dotnet build $Project --configuration Release --no-restore
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE."
}

$PublishArgs = @(
    'publish'
    $Project
    '--configuration'
    'Release'
    '--runtime'
    $Runtime
    '--self-contained'
    'true'
    '--output'
    $Dist
    '--no-restore'
    '/p:PublishSingleFile=true'
    '/p:WindowsAppSDKSelfContained=true'
    '/p:IncludeNativeLibrariesForSelfExtract=true'
    '/p:PublishTrimmed=false'
    '/p:DebugType=None'
    '/p:DebugSymbols=false'
)
& dotnet @PublishArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$ApplicationExe = Join-Path $Dist 'DeskRealm.App.exe'
if (-not (Test-Path -LiteralPath $ApplicationExe -PathType Leaf)) {
    throw "Release build validation failed. Application executable is missing: $ApplicationExe"
}

$ApplicationInfo = Get-Item -LiteralPath $ApplicationExe
if ($ApplicationInfo.Length -lt 10000000) {
    throw "Release build validation failed. Published executable is unexpectedly small: $($ApplicationInfo.Length) bytes."
}

foreach ($FileName in @('LICENSE', 'NOTICE', 'AUTHORS.md', 'THIRD_PARTY_NOTICES.md', 'CITATION.cff', 'FORK_MAINTENANCE.md', 'README.md', 'VERSION.txt')) {
    $SourceFile = Join-Path $Root $FileName
    if (-not (Test-Path -LiteralPath $SourceFile -PathType Leaf)) {
        throw "Required release notice or metadata file is missing: $SourceFile"
    }

    Copy-Item -LiteralPath $SourceFile -Destination $Dist -Force
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Restore-Desktop.ps1') -Destination $Dist -Force

Write-Host "DeskRealm release build completed: $Dist" -ForegroundColor Green
Write-Host "Application size: $($ApplicationInfo.Length) bytes"

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
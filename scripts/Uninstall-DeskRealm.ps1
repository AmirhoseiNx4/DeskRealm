[CmdletBinding()]
param(
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\DeskRealm",
    [switch]$RemoveUserConfig,
    [switch]$Quiet
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$installPath = [System.IO.Path]::GetFullPath($InstallDir).TrimEnd('\', '/')
$defaultInstallPath = [System.IO.Path]::GetFullPath("$env:LOCALAPPDATA\Programs\DeskRealm").TrimEnd('\', '/')
$markerPath = Join-Path $installPath 'DeskRealm.install.json'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskRealm'
$registeredInstallPath = $null

if (Test-Path -LiteralPath $uninstallKey) {
    $registeredInstallPath = (Get-ItemProperty -LiteralPath $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation
}

if ($registeredInstallPath -and
    -not [string]::Equals(
        [System.IO.Path]::GetFullPath($registeredInstallPath).TrimEnd('\', '/'),
        $installPath,
        [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Uninstall path does not match the registered DeskRealm installation. Expected '$registeredInstallPath', received '$installPath'."
}

if (Test-Path -LiteralPath $markerPath -PathType Leaf) {
    $marker = Get-Content -LiteralPath $markerPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($marker.ProductName -ne 'DeskRealm' -or
        -not [string]::Equals(
            [System.IO.Path]::GetFullPath([string]$marker.InstallDir).TrimEnd('\', '/'),
            $installPath,
            [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Installation marker does not match the requested DeskRealm path: $installPath"
    }
}
elseif (-not [string]::Equals($installPath, $defaultInstallPath, [System.StringComparison]::OrdinalIgnoreCase) -and
    -not $registeredInstallPath) {
    throw "Refusing to remove an unverified directory: $installPath"
}

$exePath = Join-Path $installPath 'DeskRealm.App.exe'
if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
    throw "DeskRealm executable was not found in the selected installation directory: $exePath"
}

if (-not $Quiet) {
    Write-Host 'Closing DeskRealm...'
}

$runningProcesses = @(Get-Process -Name 'DeskRealm.App' -ErrorAction SilentlyContinue)
foreach ($process in $runningProcesses) {
    try {
        if ($process.CloseMainWindow()) {
            [void]$process.WaitForExit(3000)
        }
    }
    catch {
        # The process may exit while the uninstaller is checking it.
    }

    if (-not $process.HasExited) {
        throw 'DeskRealm is still running. Exit it from the notification area and run the uninstaller again. No user data has been deleted.'
    }
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path -LiteralPath $runKey) {
    Remove-ItemProperty -LiteralPath $runKey -Name 'DeskRealm' -ErrorAction SilentlyContinue
}

$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\DeskRealm'
if (Test-Path -LiteralPath $startMenuDir) {
    Remove-Item -LiteralPath $startMenuDir -Recurse -Force
}

$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) 'DeskRealm.lnk'
if (Test-Path -LiteralPath $desktopShortcut) {
    Remove-Item -LiteralPath $desktopShortcut -Force
}

if (Test-Path -LiteralPath $installPath) {
    Remove-Item -LiteralPath $installPath -Recurse -Force
}

if (Test-Path -LiteralPath $uninstallKey) {
    Remove-Item -LiteralPath $uninstallKey -Recurse -Force
}

if ($RemoveUserConfig) {
    $roamingData = Join-Path $env:APPDATA 'DeskRealm'
    if (Test-Path -LiteralPath $roamingData) {
        Remove-Item -LiteralPath $roamingData -Recurse -Force
    }

    # DeskRealm stores logs below LocalAppData\DeskRealm\logs.
    # Do not delete the whole LocalAppData\DeskRealm directory: users may keep
    # source checkouts or other unrelated files there.
    $localDataRoot = Join-Path $env:LOCALAPPDATA 'DeskRealm'
    $logDirectory = Join-Path $localDataRoot 'logs'
    if (Test-Path -LiteralPath $logDirectory) {
        Remove-Item -LiteralPath $logDirectory -Recurse -Force
    }

    if ((Test-Path -LiteralPath $localDataRoot) -and
        @(Get-ChildItem -LiteralPath $localDataRoot -Force -ErrorAction SilentlyContinue).Count -eq 0) {
        Remove-Item -LiteralPath $localDataRoot -Force
    }

    if (-not $Quiet) {
        Write-Host 'DeskRealm user configuration, wallpapers, icon layouts and logs removed.'
    }
}
elseif (-not $Quiet) {
    Write-Host 'User configuration, wallpapers, icon layouts and logs were preserved.'
}

if (-not $Quiet) {
    Write-Host 'DeskRealm uninstalled successfully.'
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
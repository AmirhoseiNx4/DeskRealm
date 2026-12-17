[CmdletBinding()]
param(
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\DeskRealm",
    [switch]$StartAfterInstall,
    [switch]$StartWithWindows,
    [switch]$CreateDesktopShortcut
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$appSource = Join-Path $scriptRoot 'app'
$exeName = 'DeskRealm.App.exe'
$exeSource = Join-Path $appSource $exeName
$versionSource = Join-Path $appSource 'VERSION.txt'
$uninstallerSource = Join-Path $scriptRoot 'Uninstall-DeskRealm.ps1'

if (-not (Test-Path -LiteralPath $exeSource -PathType Leaf)) {
    throw "DeskRealm executable not found in install bundle: $exeSource"
}

if (-not (Test-Path -LiteralPath $versionSource -PathType Leaf)) {
    throw "DeskRealm version metadata is missing from install bundle: $versionSource"
}

$version = (Get-Content -LiteralPath $versionSource -TotalCount 1 -Encoding UTF8).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Invalid DeskRealm version in VERSION.txt: '$version'"
}

$installPath = [System.IO.Path]::GetFullPath($InstallDir).TrimEnd('\', '/')
$localAppData = [System.IO.Path]::GetFullPath($env:LOCALAPPDATA).TrimEnd('\', '/')
$roamingAppData = [System.IO.Path]::GetFullPath($env:APPDATA).TrimEnd('\', '/')
$bundlePath = [System.IO.Path]::GetFullPath($scriptRoot).TrimEnd('\', '/')

if ($installPath -eq $localAppData -or
    $installPath -eq $roamingAppData -or
    $installPath -eq [System.IO.Path]::GetPathRoot($installPath).TrimEnd('\', '/')) {
    throw "Unsafe install directory rejected: $installPath"
}

if ([string]::Equals($bundlePath, $installPath, [System.StringComparison]::OrdinalIgnoreCase) -or
    $bundlePath.StartsWith($installPath + '\', [System.StringComparison]::OrdinalIgnoreCase) -or
    $installPath.StartsWith($bundlePath + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Install directory cannot overlap the extracted install bundle: $installPath"
}

$runningProcesses = @(Get-Process -Name 'DeskRealm.App' -ErrorAction SilentlyContinue)
if ($runningProcesses.Count -gt 0) {
    foreach ($process in $runningProcesses) {
        try {
            if ($process.CloseMainWindow()) {
                [void]$process.WaitForExit(3000)
            }
        }
        catch {
            # The process may exit while the installer is checking it.
        }

        if (-not $process.HasExited) {
            throw 'DeskRealm is still running. Exit it from the notification area, then run the installer again. User data has not been changed.'
        }
    }
}

Write-Host "Installing DeskRealm $version to $installPath"
New-Item -ItemType Directory -Force -Path $installPath | Out-Null

Get-ChildItem -LiteralPath $appSource -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $installPath -Recurse -Force
}

$exeTarget = Join-Path $installPath $exeName
if (-not (Test-Path -LiteralPath $exeTarget -PathType Leaf)) {
    throw "Installation validation failed; executable is missing: $exeTarget"
}

$uninstallerTarget = Join-Path $installPath 'Uninstall-DeskRealm.ps1'
if (Test-Path -LiteralPath $uninstallerSource -PathType Leaf) {
    Copy-Item -LiteralPath $uninstallerSource -Destination $uninstallerTarget -Force
}
elseif (-not (Test-Path -LiteralPath $uninstallerTarget -PathType Leaf)) {
    throw 'Uninstaller is missing from the install bundle and installation directory.'
}

$installMarker = [ordered]@{
    ProductName = 'DeskRealm'
    Version = $version
    InstallDir = $installPath
    OriginalAuthor = 'Ayahua'
    Maintainer = 'AmirhoseiNx4'
    InstalledAt = [DateTimeOffset]::Now.ToString('o')
}
$installMarker | ConvertTo-Json -Depth 4 |
    Set-Content -LiteralPath (Join-Path $installPath 'DeskRealm.install.json') -Encoding UTF8

$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\DeskRealm'
New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null

$shell = New-Object -ComObject WScript.Shell

$startShortcutPath = Join-Path $startMenuDir 'DeskRealm.lnk'
$startShortcut = $shell.CreateShortcut($startShortcutPath)
$startShortcut.TargetPath = $exeTarget
$startShortcut.WorkingDirectory = $installPath
$startShortcut.IconLocation = "$exeTarget,0"
$startShortcut.Description = 'DeskRealm - Windows virtual desktop workspaces'
$startShortcut.Save()

if ($CreateDesktopShortcut) {
    $desktopShortcutPath = Join-Path ([Environment]::GetFolderPath('Desktop')) 'DeskRealm.lnk'
    $desktopShortcut = $shell.CreateShortcut($desktopShortcutPath)
    $desktopShortcut.TargetPath = $exeTarget
    $desktopShortcut.WorkingDirectory = $installPath
    $desktopShortcut.IconLocation = "$exeTarget,0"
    $desktopShortcut.Description = 'DeskRealm - Windows virtual desktop workspaces'
    $desktopShortcut.Save()
}

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskRealm'
New-Item -Path $uninstallKey -Force | Out-Null
$uninstallCommand = '"{0}" -NoProfile -ExecutionPolicy Bypass -File "{1}"' -f (Join-Path $PSHOME 'powershell.exe'), $uninstallerTarget
$uninstallValues = @{
    DisplayName = 'DeskRealm'
    DisplayVersion = $version
    Publisher = 'Ayahua (original author); maintained by AmirhoseiNx4'
    InstallLocation = $installPath
    DisplayIcon = "$exeTarget,0"
    UninstallString = $uninstallCommand
    QuietUninstallString = "$uninstallCommand -Quiet"
    NoModify = 1
    NoRepair = 1
}
foreach ($entry in $uninstallValues.GetEnumerator()) {
    New-ItemProperty -Path $uninstallKey -Name $entry.Key -Value $entry.Value -PropertyType $(
        if ($entry.Value -is [int]) { 'DWord' } else { 'String' }
    ) -Force | Out-Null
}

if ($StartWithWindows) {
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    New-Item -Path $runKey -Force | Out-Null
    Set-ItemProperty -Path $runKey -Name 'DeskRealm' -Value ('"{0}"' -f $exeTarget)
    Write-Host 'Startup with Windows enabled.'
}

Write-Host "DeskRealm $version installed successfully."
Write-Host "Start menu shortcut: $startShortcutPath"
Write-Host 'Existing DeskRealm user configuration and icon layouts were preserved.'

if ($StartAfterInstall) {
    Start-Process -FilePath $exeTarget -WorkingDirectory $installPath
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
# Installation and local development

## Public release

Download the single **DeskRealm-Setup.exe** asset from the [Releases page](https://github.com/AmirhoseiNx4/DeskRealm/releases/latest).

1. Open `DeskRealm-Setup.exe`.
2. Continue through the short setup wizard and finish installation.
3. Launch DeskRealm from the Start Menu or let Setup launch it at the end.

The installer is per-user and does not require Administrator rights. It uses a fixed installation path and does not show a folder-selection page:

- **Application files:** `%LOCALAPPDATA%\Programs\DeskRealm`
- **Managed virtual-desktop folders:** `%LOCALAPPDATA%\DeskRealm\Realms`
- **Configuration and saved icon layouts:** `%APPDATA%\DeskRealm`
- **Deleted-desktop recovery copies:** `Documents\DeskRealm Backups`

Setup creates a Start Menu shortcut only. It does not create files, folders, or shortcuts on the physical Desktop. The original Windows Desktop folder remains native; other managed virtual desktops use separate folders.

The public release contains only `DeskRealm-Setup.exe` and `SHA256SUMS.txt`. There is no Portable package or ZIP install bundle.

## Upgrade and uninstall

Exit DeskRealm before upgrading if Setup reports that the application is still running. Setup preserves existing configuration, desktop GUID assignments, saved icon layouts, wallpapers, managed desktop folders, and recovery backups.

Uninstall DeskRealm through **Windows Settings → Apps → Installed apps**. Ordinary uninstall removes the application, its Start Menu shortcut and the DeskRealm startup Run value when it points to this installation. It deliberately preserves user data. Review and remove personal data manually only if you intend to delete it; recovery backups are independent of the application installation.

## Source development

Run the app from the repository:

    .\scripts\Run-DeskRealm.ps1

Build the self-contained Windows application:

    .\scripts\Build-Release.ps1

Build the single-file Setup installer after publishing:

    .\scripts\Build-Setup.ps1 -SkipPublish

Build-Setup.ps1 requires Inno Setup 6 (ISCC.exe). Without -SkipPublish, it runs Build-Release.ps1 first.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11
- 64-bit Windows (x64)
- .NET 10 SDK selected by global.json for source builds
- Windows App SDK dependencies restored through NuGet
- Inno Setup 6 for local Setup.exe compilation
- PowerShell for repository scripts

End users do not need to install .NET or Inno Setup; the released installer contains the self-contained win-x64 application.

## Upgrade notes

- Configuration schema v20 moves the old default Desktop\DeskRealm managed-folder root to %LOCALAPPDATA%\DeskRealm\Realms. The original Windows Desktop path is not changed.
- Existing virtual-desktop GUIDs, assignments, folder names, user settings, and saved icon layouts are retained during that root migration.
- When a virtual desktop is deleted, DeskRealm creates and verifies a recovery copy under Documents\DeskRealm Backups before retiring its managed folder and active layout. A newly created desktop with the same visible name starts with a fresh folder and layout.
- The icon-layout schema remains version 4. Older JSON layout files remain readable. The fork uses physical monitor identities when Windows exposes them and does not guess when a saved monitor cannot be identified safely.
- Virtual-desktop enumeration follows the full GUID list exposed by Windows; there is no fixed four- or five-desktop limit in the application.

## Troubleshooting

- **Setup says DeskRealm is running:** quit DeskRealm from its notification-area menu, then run Setup again.
- **Tray icon missing after Explorer restart:** restart DeskRealm from Diagnostics, then inspect %LOCALAPPDATA%\DeskRealm\logs\deskrealm.log.
- **Wallpaper preview unavailable:** Windows exposed a missing or unreadable wallpaper path. DeskRealm leaves Windows unchanged; select a new image through the card or editor to create a managed preview.
- **OneDrive Desktop backup enabled:** read [Safety and privacy](SAFETY_AND_PRIVACY.md) before enabling automation.

## Fork attribution

DeskRealm was originally created by Ayahua. This independently maintained fork is maintained by AmirhoseiNx4. See [Fork maintenance and attribution](../FORK_MAINTENANCE.md).

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
# DeskRealm — Windows Virtual Desktop Manager & Multi-Monitor Workspace Organizer

[![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?logo=windows)](https://www.microsoft.com/windows)
[![License: Apache-2.0](https://img.shields.io/badge/License-Apache--2.0-green.svg)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/AmirhoseiNx4/DeskRealm?display_name=tag)](https://github.com/AmirhoseiNx4/DeskRealm/releases/latest)
[![Architecture](https://img.shields.io/badge/Architecture-x64-lightgrey)](#requirements)

**DeskRealm is an open-source Windows virtual desktop manager that turns Windows Task View desktops into organised, named workspaces.** Give each managed desktop its own folder, wallpaper, hotkeys, protection settings and icon layout — including layouts that stay on the same physical monitor when you change displays.

This is an independently maintained community fork of the original [DeskRealm project by Ayahua](https://github.com/ekimaku/DeskRealm). Multi-monitor, desktop-count, safety and release/installer improvements in this fork are maintained by **AmirhoseiNx4**. This is not an official upstream release.

## Why DeskRealm?

Windows already has virtual desktops. DeskRealm adds the workspace organisation and continuity that Task View does not provide by itself.

- **A workspace for every Windows virtual desktop:** identify desktops by their Windows GUIDs, not by their current position or visible name. DeskRealm follows the complete desktop list reported by Windows; it does not impose a four- or five-desktop application limit.
- **Separate managed Desktop folders:** keep work, study, gaming and personal shortcuts in different workspaces without moving files during an ordinary desktop switch.
- **Per-monitor icon layouts:** save and restore icon positions on the same physical display, even when Windows changes which monitor is Primary or renumbers a display.
- **Safer multi-monitor behaviour:** icons belonging to a disconnected or unidentified monitor are not guessed onto another screen.
- **The original Windows Desktop stays native:** DeskRealm does not capture, rearrange, restore or delete the icon layout of the user's original Windows Desktop folder.
- **Workspace controls in Realm Studio:** manage names, wallpapers, hotkeys, locks, layout variants and the default startup workspace from one WinUI 3 interface.
- **Local-first and private:** configuration, wallpapers, logs and layouts stay in the current Windows user profile. DeskRealm does not require an account, cloud service or remote DeskRealm server.

## Screenshots

**Switching between Windows virtual desktops while keeping managed workspaces organised**

![DeskRealm switching between Windows desktop realms while keeping each workspace organised](https://github.com/user-attachments/assets/80818a95-7ed6-40e8-915c-afb4475325f5)

**Realm Studio — workspace wallpaper, hotkey, lock and default controls**

![Realm Studio dashboard showing direct per-realm controls](https://github.com/user-attachments/assets/33d0f1e5-d6c0-4177-9074-ee8a20178d12)

## Multiple desktops and monitor behaviour

DeskRealm reads the virtual-desktop GUID list exposed by Windows and creates a profile for each live desktop. The number of workspaces is not hard-coded to three, four, five or another small fixed count. The application follows the desktops Windows currently exposes; practical limits are determined by Windows and the available system resources.

For managed workspaces, saved icon positions are associated with physical monitor identity and monitor-relative coordinates. A Primary-monitor change does not redirect an icon to a different physical screen. If a monitor is disconnected, DeskRealm leaves its icons under Windows' control instead of guessing a replacement display.

The original Windows Desktop folder is deliberately excluded from DeskRealm's icon-layout manager. Windows Explorer retains native placement behaviour for that folder. Per-monitor icon-layout persistence applies to the other managed virtual-desktop workspaces.

## Download and install

**Recommended for most users:** download the single installer from the [latest DeskRealm release](https://github.com/AmirhoseiNx4/DeskRealm/releases/latest).

1. Download `DeskRealm-Setup.exe`.
2. Run Setup and complete the short installation.
3. Launch DeskRealm from the Start Menu.

The installer is per-user, uses a fixed installation path, requires no Administrator rights and creates a Start Menu shortcut only. It does not place application files or shortcuts on the physical Windows Desktop.

- **Application:** `%LOCALAPPDATA%\Programs\DeskRealm`
- **Managed workspace folders:** `%LOCALAPPDATA%\DeskRealm\Realms`
- **Configuration and saved icon layouts:** `%APPDATA%\DeskRealm`
- **Deleted-desktop recovery copies:** `Documents\DeskRealm Backups`

Upgrades and ordinary uninstall preserve configuration, desktop assignments, managed workspace folders, saved layouts, wallpapers and recovery backups. Uninstall removes the application and its Start Menu shortcut; personal data is intentionally left for the user to review.

The release publishes one `DeskRealm-Setup.exe` installer and `SHA256SUMS.txt`. There is no Portable or ZIP package.

## Important safety note

DeskRealm switches the visible workspace by changing the current Windows user's **Desktop Known Folder** to the folder assigned to the active virtual desktop. It does not move your files during an ordinary switch, but this is a Windows shell integration and should be understood before enabling automation.

If OneDrive is backing up your Desktop, read [Safety and privacy](docs/SAFETY_AND_PRIVACY.md) before first-run setup. The first-run association is explicit; review the selected desktop before continuing.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11
- 64-bit Windows (x64)
- End users do **not** need to install .NET separately; the release is self-contained.

For source development, use the .NET SDK selected by `global.json`, PowerShell and Inno Setup 6 to compile the Windows installer.

## Build from source

```powershell
# Run the app from the repository
.\scripts\Run-DeskRealm.ps1

# Build the self-contained Windows application
.\scripts\Build-Release.ps1

# Build the single Setup.exe installer
.\scripts\Build-Setup.ps1 -SkipPublish
```

The regression harness can be run with:

```powershell
dotnet run --project tests/PrimaryMonitorMapper/PrimaryMonitorMapper.Tests.csproj --configuration Release
```

See [Installation](docs/INSTALLATION.md), [Architecture](docs/ARCHITECTURE.md), [Configuration](docs/CONFIGURATION.md), [Safety and privacy](docs/SAFETY_AND_PRIVACY.md) and [Release process](docs/RELEASE_PROCESS.md).

## What's new in v0.8.6

- Removed the artificial 32-desktop validation ceiling for legacy desktop hotkey entries.
- Extracted Windows virtual-desktop GUID parsing into a count-independent parser and added coverage for 1, 2, 3, 4, 5, 10, 32 and 64 desktop records.
- Centralised native Desktop and managed-folder safety checks.
- Prevented the original Windows Desktop from being captured during initial association or included in deleted-desktop folder backups.
- Hardened Setup version metadata and cleanup of the Windows startup entry during uninstall.
- Rebuilt the single per-user Setup installer and checksum for this release.

See the [v0.8.6 release notes](docs/release-notes/v0.8.6.md) for the full change list and validation record.

## Attribution and license

DeskRealm was originally created by **Ayahua**. This fork retains the original project notices and is distributed under the **Apache License 2.0**. Fork-specific changes are maintained by **AmirhoseiNx4**. See [LICENSE](LICENSE), [NOTICE](NOTICE), [AUTHORS.md](AUTHORS.md), [CITATION.cff](CITATION.cff) and [Fork maintenance and attribution](FORK_MAINTENANCE.md).

This repository is an independent fork, not an official release or endorsement by the upstream author.

## Feedback and support

Found a bug or have an idea? [Open an issue](https://github.com/AmirhoseiNx4/DeskRealm/issues) and include:

- DeskRealm version and Windows build;
- number of virtual desktops and connected physical displays;
- which display Windows marks as Primary;
- the action that triggered the problem and whether it is repeatable;
- a relevant log excerpt with personal paths and names removed.

If DeskRealm makes your Windows virtual desktops easier to organise, consider giving the project a **star**. It helps other Windows users discover the project and gives the maintainer a useful signal.

---

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
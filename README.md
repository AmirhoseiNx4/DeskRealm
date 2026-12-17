# DeskRealm 0.8.6

[![Build and release](https://github.com/AmirhoseiNx4/DeskRealm/actions/workflows/build-and-release.yml/badge.svg)](https://github.com/AmirhoseiNx4/DeskRealm/actions/workflows/build-and-release.yml)

**Give every Windows virtual desktop its own workspace—and keep its icons on the correct physical monitor.**

DeskRealm is a Windows virtual-desktop workspace manager. For each managed virtual desktop, it maintains a separate workspace folder, wallpaper, hotkeys and saved icon layout. Layouts are associated with physical-monitor identity, so changing the Primary display or Windows renumbering screens does not send your icons to the wrong monitor.

This is an independently maintained fork of the original DeskRealm project by Ayahua. It is not an official upstream release.

## Download DeskRealm

**[Download DeskRealm-Setup.exe — the official Windows installer](https://github.com/AmirhoseiNx4/DeskRealm/releases/latest/download/DeskRealm-Setup.exe)**

The Windows x64 installer is the **only official DeskRealm application package**. There is no portable or standalone app version.

- Per-user installation under your Windows account; no administrator rights required.
- Self-contained package; no separate .NET installation required.
- SHA-256 for version 0.8.6: `78b4ef68316dfd3be0cc987990ed8e50800ec37b9dbce9842a55bf4c60457552`.

GitHub may also display automatic **Source code (ZIP/TAR)** archives. Those contain repository source files; they are not runnable portable editions of DeskRealm.

## What DeskRealm helps you manage

- **Separate workspaces:** keep workspace folders and settings distinct for each managed Windows virtual desktop.
- **Monitor-aware icon layouts:** save icon positions against physical-monitor identity, not just a screen number or the current Primary display.
- **Dynamic desktop detection:** identify Windows virtual desktops by their GUIDs instead of relying on a small fixed desktop-count assumption.
- **Safer monitor changes:** handle disconnected or unidentified monitors conservatively so layouts are less likely to be restored to the wrong screen.
- **Native Desktop protection:** leave the original Windows Desktop under normal Explorer management and exclude it from DeskRealm-managed icon capture and deleted-desktop recovery.
- **Workspace customization:** configure names, wallpapers, hotkeys, layout locks and other per-workspace settings.
- **Local-first operation:** no DeskRealm account or cloud service is required.

## Install

1. Download `DeskRealm-Setup.exe` from the Releases page.
2. Run the installer. It installs DeskRealm for the current Windows user and does not require Administrator privileges.
3. Launch DeskRealm from the Start Menu.

Uninstalling the application preserves personal configuration, managed workspace folders, saved layouts, wallpapers and recovery backups.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- 64-bit Windows (x64).

## Build and test from source

Use the .NET SDK selected by `global.json` and Inno Setup 6.

```powershell
dotnet run --project tests/PrimaryMonitorMapper/PrimaryMonitorMapper.Tests.csproj --configuration Release
.\scripts\Build-Release.ps1
.\scripts\Build-Setup.ps1 -SkipPublish
```

## Version 0.8.6

This release adds dynamic virtual-desktop enumeration, physical-monitor-aware layout persistence, safer handling of the native Windows Desktop, deleted-desktop recovery safeguards and updated per-user installer/uninstall behaviour.

## License and attribution

Licensed under Apache-2.0. DeskRealm was originally created by **Ayahua**; this independent fork is maintained by **AmirhoseiNx4**. See [LICENSE](LICENSE), [NOTICE](NOTICE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

[Report a bug or request a feature](https://github.com/AmirhoseiNx4/DeskRealm/issues).

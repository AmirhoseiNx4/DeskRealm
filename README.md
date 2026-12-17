# DeskRealm 0.8.6

[![Build and release](https://github.com/AmirhoseiNx4/DeskRealm/actions/workflows/build-and-release.yml/badge.svg)](https://github.com/AmirhoseiNx4/DeskRealm/actions/workflows/build-and-release.yml)

**A Windows virtual-desktop workspace manager with physical-monitor-aware icon layouts.**

DeskRealm gives each managed Windows virtual desktop its own workspace folder, wallpaper, hotkeys and saved icon layout. Layouts stay associated with the same physical monitor when Windows changes the Primary display or renumbers screens.

This is an independently maintained fork of the original DeskRealm project by Ayahua. It is not an official upstream release.

## Downloads

Get the latest version from the [DeskRealm Releases page](https://github.com/AmirhoseiNx4/DeskRealm/releases/latest).

| File | Purpose |
|---|---|
| `DeskRealm-Setup.exe` | Recommended per-user Windows installer |
| `DeskRealm-Standalone-x64.zip` | Run without installing: extract and launch `DeskRealm.App.exe` |
| `SHA256SUMS.txt` | SHA-256 checksums for both downloads |

GitHub also provides the source-code ZIP and TAR archive for the release tag.

## Main features

- Separate managed workspace folders for Windows virtual desktops.
- Desktop identification by Windows GUID, without a small fixed desktop-count limit.
- Saved icon positions associated with physical monitor identity.
- Safe handling when a monitor disconnects or Windows changes the Primary display.
- The original Windows Desktop remains under normal Explorer management.
- Per-workspace names, wallpapers, hotkeys, locks and layout settings.
- Local-first operation; no DeskRealm account or cloud service is required.

## Install or run

**Installer:** download `DeskRealm-Setup.exe`, run it, then launch DeskRealm from the Start Menu. Installation is per-user and does not require Administrator rights.

**No-install ZIP:** extract `DeskRealm-Standalone-x64.zip` to a folder and run `DeskRealm.App.exe`. This package does not install the application, but settings and workspace data are still stored in the current Windows user profile.

Uninstalling the installed application preserves personal configuration, managed workspace folders, saved layouts, wallpapers and recovery backups.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- 64-bit Windows (x64).
- The published downloads are self-contained; a separate .NET installation is not required.

## Build and test from source

Use the .NET SDK selected by `global.json` and Inno Setup 6.

```powershell
dotnet run --project tests/PrimaryMonitorMapper/PrimaryMonitorMapper.Tests.csproj --configuration Release
.\scripts\Build-Release.ps1
.\scripts\Build-Setup.ps1 -SkipPublish
```

## Version 0.8.6

This release includes dynamic virtual-desktop enumeration, safer handling of the native Windows Desktop, physical-monitor-aware layout persistence, deleted-desktop recovery safeguards, and updated per-user installer/uninstall behaviour.

## License and attribution

Licensed under Apache-2.0. DeskRealm was originally created by **Ayahua**; this independent fork is maintained by **AmirhoseiNx4**. See [LICENSE](LICENSE), [NOTICE](NOTICE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

[Report a bug or request a feature](https://github.com/AmirhoseiNx4/DeskRealm/issues).

# DeskRealm release process

## PowerShell source compatibility

All executable PowerShell scripts in DeskRealm are intentionally ASCII-only. Public Markdown documents may use Unicode typography, but PowerShell scripts must construct any required Unicode characters at runtime. This keeps Windows PowerShell 5.1 parsing deterministic when a repository is extracted without a UTF-8 BOM.

## Repository safety

The original repository is `https://github.com/ekimaku/DeskRealm.git` and must remain the read-only `upstream` remote. The independently maintained fork is `https://github.com/AmirhoseiNx4/DeskRealm.git` and is the only publish destination.

Before a release, confirm the local `origin` remote points to the fork and `upstream` points to the original project. Never push a fork release to the upstream repository.

## Local release validation

1. Start from the intended fork history and review the complete source and installer diff.
2. Align `VERSION.txt`, project version, `CITATION.cff`, `CHANGELOG.md`, `README.md`, release notes and release-control validation.
3. Run the deterministic regression harness.
4. Run the live Windows display integration check when multiple displays are available.
5. Parse all executable PowerShell scripts and verify the Inno Setup 6 installer script.
6. Build the self-contained win-x64 application and the single `DeskRealm-Setup.exe`.
7. Verify the SHA-256 manifest, then perform isolated install, upgrade and ordinary-uninstall smoke tests.
8. Keep generated output, local configuration, logs, local backups and release binaries out of source commits.

## CI policy

GitHub Actions uses two security scopes:

    pull request / main push
    -> read-only Windows restore, build, regression tests and self-contained publish
    -> compile single Setup.exe with Inno Setup 6
    -> upload Setup.exe and SHA256SUMS.txt

    tag vX.Y.Z
    -> same Windows build and validation
    -> tag-only release job with contents: write
    -> GitHub Release containing Setup.exe and SHA256SUMS.txt only

The tag must match `VERSION.txt`, and both `docs/release-notes/vX.Y.Z.md` and `docs/validation/vX.Y.Z-release-control.md` must exist.

## Public release rule

Publish only after the Windows build, regression tests, Setup compilation, clean install, upgrade, ordinary uninstall and focused smoke validation pass.

For DeskRealm, the critical smoke set includes realm switching and layout restore, native Desktop safety, rename → Explorer restart/reboot → Task View, tray recovery, wallpaper sync, direct controls, deleted-desktop recovery, same-name desktop recreation and backup retention.

The installer is per-user, uses a fixed path, requires no Administrator rights and creates a Start Menu shortcut only. Ordinary uninstall preserves user data and removes only the DeskRealm startup entry associated with this installation.

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
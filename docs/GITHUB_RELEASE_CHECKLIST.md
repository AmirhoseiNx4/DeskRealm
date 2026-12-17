# GitHub release checklist — v0.8.6

## Repository safety and attribution

- [ ] Confirm the local repository is the intended DeskRealm fork.
- [ ] Confirm `upstream` points to https://github.com/ekimaku/DeskRealm.git.
- [ ] Confirm `origin` points to https://github.com/AmirhoseiNx4/DeskRealm.git; never push to upstream.
- [ ] Confirm the fork is public and the authenticated GitHub account is AmirhoseiNx4.
- [x] Preserve the original LICENSE and NOTICE, credit Ayahua, and identify AmirhoseiNx4 as the independent fork maintainer.
- [x] Review the release diff, including the desktop-count parser, native Desktop protection and installer changes.
- [ ] Confirm generated backups, logs, local configuration and build artifacts are not staged.

## Freeze and local validation

- [x] Align VERSION.txt, project version, CITATION.cff, CHANGELOG, README and release-note headings to 0.8.6.
- [x] Run the deterministic regression harness, including dynamic desktop-count and malformed-GUID cases.
- [x] Run the live Windows display integration check on the current multi-monitor setup.
- [x] Verify that the current four-desktop Windows session remains unchanged.
- [ ] Parse all executable PowerShell scripts and compile scripts/DeskRealm-Setup.iss with Inno Setup 6.
- [ ] Verify Setup.exe installs to the fixed per-user path without a directory-selection page or Administrator request.
- [ ] Verify Setup creates a Start Menu shortcut only and does not create Desktop files or shortcuts.
- [ ] Test upgrade, ordinary uninstall, and user-data preservation in an isolated profile.
- [x] Verify source-level protections for native Desktop association and deleted-desktop recovery.
- [ ] Verify SHA256SUMS.txt against DeskRealm-Setup.exe.

## Commit and tag

Only after all checks pass:

    git add <reviewed-source-and-documentation-files>
    git commit -m "release: DeskRealm v0.8.6 dynamic virtual desktop support"
    git tag -a v0.8.6 -m "DeskRealm v0.8.6"
    git push origin main
    git push origin v0.8.6

The local remote named `origin` must point to the fork, not upstream.

## GitHub Actions and release assets

- [ ] Confirm the Windows build and regression tests pass for tag v0.8.6.
- [ ] Confirm the GitHub release is created from docs/release-notes/v0.8.6.md.
- [ ] Confirm release assets include only:
  - DeskRealm-Setup.exe
  - SHA256SUMS.txt
- [ ] Download Setup.exe from GitHub and test it from a clean Windows profile.
- [ ] Verify ordinary uninstall preserves configuration, managed desktop folders, icon layouts, wallpapers and recovery backups.

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
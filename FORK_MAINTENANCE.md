# DeskRealm fork maintenance and attribution

This repository is an independently maintained community fork of **DeskRealm**.

## Project provenance

- **Original project:** DeskRealm
- **Original author:** Ayahua
- **Original repository:** https://github.com/ekimaku/DeskRealm
- **Original and derivative license:** Apache License 2.0
- **Fork maintainer:** AmirhoseiNx4
- **Maintained fork version:** 0.8.6

This repository is not an official upstream release and is not published on behalf of Ayahua. The DeskRealm name is retained to identify the upstream project from which this derivative is built.

## What this fork changes

The main development focus is reliable icon layout persistence and safer Windows virtual-desktop management:

1. Capture physical monitor identities through the Windows Display Configuration (CCD) API.
2. Store each managed desktop icon's physical monitor identity and relative coordinates.
3. Restore icons to their original connected physical monitor independently of the current Primary role.
4. Avoid remapping icons from disconnected or unidentified monitors onto another display.
5. Handle Windows GDI display renumbering without treating labels such as `DISPLAY1` as physical identity.
6. Preserve icon collection order and verify stable positions after Explorer reflow.
7. Preserve existing layout variants and refuse unsafe captures rather than replacing valid saved data.
8. Keep the original Windows Desktop under Explorer's native icon-placement behaviour.
9. Parse the complete Windows virtual-desktop GUID list without a small fixed desktop-count assumption.
10. Protect the original Desktop path from layout capture and deleted-desktop folder backup operations.
11. Harden per-user installation and uninstallation so ordinary removal preserves user data and unrelated files.

See [CHANGELOG.md](CHANGELOG.md) and [docs/release-notes/v0.8.6.md](docs/release-notes/v0.8.6.md) for the release-specific change list.

## Attribution and licensing

The original source, copyright notices, Apache-2.0 license, and upstream NOTICE are retained. Fork-specific modifications are attributed to AmirhoseiNx4 in this repository's NOTICE and in modified source files where a file-level notice is appropriate.

Apache-2.0 permits redistribution of modified source and object forms when its conditions are met. This license does not grant rights to use the original author's trademarks as an endorsement or to describe this fork as an official upstream release.

## Reporting issues

Please report issues against the exact fork release and include:
- DeskRealm version;
- Windows version and build;
- number of virtual desktops and connected displays;
- which display Windows marks Primary;
- whether the issue occurs after connecting/disconnecting a monitor or switching virtual desktops;
- the relevant DeskRealm log excerpt, with personal paths or names redacted.

Do not attach private configuration files or desktop contents unless they are necessary and have been reviewed for sensitive information.

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
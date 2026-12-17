# Changelog

## v0.8.6 — Dynamic virtual desktops, native Desktop protection and installer hardening

> Independently maintained DeskRealm fork. Original project by Ayahua; fork-specific changes maintained by AmirhoseiNx4. This is not an official upstream release.

### Added
- Added a count-independent parser for the complete Windows `VirtualDesktopIDs` registry value. Each 16-byte GUID is parsed without a fixed application desktop-count cap.
- Added regression coverage for desktop lists containing 1, 2, 3, 4, 5, 10, 32 and 64 GUID records, including malformed and empty registry values.
- Added a reusable policy for identifying the original Windows Desktop by its assigned GUID and canonical path, rather than assuming a desktop number or visible name.
- Added validation for legacy number-based hotkey keys without an artificial 32-desktop ceiling.

### Fixed
- Prevented the initial original-Desktop association path from saving an icon layout for the native Windows Desktop.
- Prevented deleted-desktop recovery from treating the user's original Windows Desktop folder as a disposable managed realm folder.
- Centralised managed-folder path checks so the original Desktop and the managed-root directory itself cannot be treated as ordinary managed realm folders.
- Made installer file-version metadata follow the release version instead of retaining a hard-coded older version.
- Hardened the Setup build script so a stale installer cannot be mistaken for a successful new build.
- Added conditional uninstall cleanup for the DeskRealm Windows startup entry, without deleting another executable's startup value or user data.

### Compatibility and safety
- Desktop identity remains based on Windows virtual-desktop GUIDs; current ordering and visible names are not used as persistent identity.
- No three-, four-, five- or 32-desktop application limit is introduced.
- The original Windows Desktop remains under Explorer's native icon-placement behaviour.
- The installer remains a single per-user `DeskRealm-Setup.exe`, uses the fixed install directory, requires no Administrator rights and creates a Start Menu shortcut only.
- Ordinary uninstall removes application files and the DeskRealm startup entry while preserving configuration, managed realm folders, icon layouts, wallpapers and recovery backups.
- Original Apache-2.0 licensing and upstream attribution are retained.

### Validation
- The deterministic regression harness passes, including the new desktop-count and GUID-parser tests.
- The live Windows display integration check passes on the current three-monitor configuration.
- The current Windows session exposes four virtual desktops; the release checks did not create, delete or reorder them.
- Release build and installer smoke-test results are recorded in [v0.8.6 release control](docs/validation/v0.8.6-release-control.md).

### Attribution
Original DeskRealm project by Ayahua. Fork-specific changes maintained by AmirhoseiNx4. Licensed under Apache-2.0; see LICENSE, NOTICE and FORK_MAINTENANCE.md.

## v0.8.5 — Native Windows Desktop placement and per-monitor layout isolation

> Independently maintained DeskRealm fork. Original project by Ayahua; this fork's changes are maintained by AmirhoseiNx4. This is not an official upstream release.

### Fixed
- The original Windows Desktop (Desktop 1) is no longer captured, saved, restored, locked, or deleted by DeskRealm's icon-layout manager. Windows Explorer remains responsible for its native icon placement, including Primary-display changes.
- Automatic desktop switching, display-topology recovery, startup reconciliation, manual Save/Restore, and Shell-readiness retries all skip the native Desktop.
- The Icon Layout manager omits the native Desktop, while managed virtual desktops retain their independent per-monitor layouts and physical-monitor identity mapping.
- Legacy icon-layout files for the native Desktop are preserved on disk but are no longer read or modified.

### Validation
- Added regression tests for native Desktop path classification, including case-insensitive and trailing-separator handling.
- Retained the v0.8.3 per-monitor regression suite covering Primary-role changes, GDI display renumbering, disconnected monitors, and same-physical-monitor restoration.
- Release build and Setup installation must pass before the local upgrade is considered complete.

## v0.8.4 — Safe virtual-desktop storage, deletion recovery, and single Setup installer

> Independently maintained DeskRealm fork. Original project by Ayahua; this fork's changes are maintained by AmirhoseiNx4. This is not an official upstream release.

### Added
- Added a fixed per-user managed-folder root at %LOCALAPPDATA%\DeskRealm\Realms, keeping virtual-desktop folders out of the physical Windows Desktop.
- Added configuration schema v20 migration for installations that used the old Desktop\DeskRealm default. The migration relocates the existing folders, rewrites path-based references, preserves custom roots, and refuses conflicting or linked entries instead of overwriting them.
- Added SHA-256-verified recovery copies for deleted virtual desktops under Documents\DeskRealm Backups, including managed files, icon layouts, wallpapers, and a recovery manifest.
- Added regression coverage for deleted-desktop backup verification, folder retirement, stale-layout cleanup, same-name desktop recreation, and protection of still-live shared folders.
- Added a single per-user DeskRealm-Setup.exe installer with a fixed installation directory, Start Menu shortcut, and no Desktop shortcut.

### Fixed
- Fixed deleted virtual desktops leaving behind active folders and icon-layout files that could be reused by a newly created desktop with the same visible name.
- Fixed stale archived profiles being eligible for automatic reuse. A deleted desktop's backup is kept for manual recovery and is never loaded automatically into a new desktop.
- Ensured folder and layout retirement occurs only after the recovery copy is verified. If backup creation or verification fails, the original desktop data remains untouched.
- Kept the original Windows Desktop path separate from managed virtual-desktop storage.

### Compatibility and safety
- Existing virtual-desktop GUIDs, assignments, icon layouts, wallpapers, and user settings are preserved during the storage-root migration.
- Custom managed-folder roots are preserved; only the old built-in Desktop\DeskRealm default is migrated.
- Ordinary uninstall removes application files and the Start Menu shortcut but does not delete configuration, managed desktop folders, or recovery backups.
- Public distribution is a single Setup.exe plus SHA256SUMS.txt. No Portable or ZIP install package is produced.

### Validation
- Release application build completed with zero compiler warnings and zero errors.
- Per-monitor and deleted-desktop regression harness passed.
- The current user's four managed desktop folders were migrated to the LocalAppData root, with all eight files SHA-256 verified against a separate Documents backup.
- Final Setup compilation, installation, upgrade, and uninstall smoke tests must pass before publishing the GitHub release.

## v0.8.3 — Multi-monitor layout reliability and release hardening

> Independently maintained DeskRealm fork. Original project by Ayahua; this fork's changes are maintained by AmirhoseiNx4. This is not an official upstream release.

### Added
- Added Windows Display Configuration (CCD) monitor identity capture so saved layouts can follow the same physical display when Windows renumbers GDI labels.
- Added per-monitor icon layout mapping, relative-coordinate scaling, and regression coverage for display reconnection, resolution changes, Primary-role changes, and disconnected monitors.
- Added a release regression harness for physical monitor mapping and safe legacy-layout handling.
- Added install metadata, Start Menu and optional desktop shortcuts, Windows uninstall registration, and a per-user uninstall path.

### Fixed
- Fixed icon layouts being treated as one Primary-monitor layout. Icons are now restored to the same connected physical monitor where they were saved, regardless of which connected monitor Windows currently marks Primary.
- Fixed Primary-monitor changes preventing restoration of icons on other still-connected monitors.
- Prevented a recycled GDI label such as `DISPLAY2` from redirecting an icon to a different known physical monitor.
- Prevented icons belonging to disconnected displays from being moved onto the remaining display or the current Primary monitor.
- Prevented a saved physical identity from borrowing geometry from a different source display when its original monitor is missing.
- Preserved the user's icon collection order; no coordinate-based sorting is applied.
- Refused to save captures with off-screen or unmapped icon positions, preserving the previous valid layout instead.
- Required repeated stable verification of the full target icon set after Explorer reflow; a transient one-time match is no longer reported as a verified restore.
- Preserved existing topology variants when a new monitor arrangement is saved.
- Corrected the uninstaller so its optional user-data cleanup removes DeskRealm's log folder, not the entire LocalAppData\DeskRealm directory or unrelated source checkouts.

### Compatibility and safety
- Layout schema version is now 4; older JSON layouts remain readable.
- Legacy GDI-only layouts are matched by GDI name only when neither the saved icon nor the saved/current display snapshots provide a physical identity. If a physical identity is known on either side, DeskRealm will not guess from a legacy label.
- Windows remains responsible for Primary-display selection and its native display settings. DeskRealm does not change monitor order or toggle Auto Arrange.
- Existing user configuration, wallpapers, and icon layouts are preserved during install and ordinary uninstall. Removing user data requires the explicit `-RemoveUserConfig` option.

### Validation
- Release build completed with zero compiler warnings and zero errors.
- The per-monitor regression harness covers simulated three-monitor layouts and an opt-in live Windows CCD integration check.
- Public release still requires the final clean-install/upgrade/uninstall smoke test and GitHub Actions validation.

## Development milestones (not separately published)

### v0.7.6 — Internal pre-release candidate (superseded by v0.8.3)

Internal pre-release milestone; not separately published.

### Fixed
- Removed the forced Primary-monitor remapping from icon capture, save, locked-layout merge, and restore.
- Each captured icon now records the physical monitor identity reported by Windows Display Configuration (CCD), plus its monitor-relative position.
- Restore targets the same physical monitor, even when Windows renumbers GDI labels such as DISPLAY1/DISPLAY2 or the monitor changes desktop coordinates.
- When the Primary monitor changes and no saved variant exists for the new Primary, DeskRealm does not restore an older Primary-specific layout over Windows' native icon movement. It keeps the current positions and records a separate topology variant. If a matching variant already exists, that variant is restored.
- When a saved monitor is disconnected, its icons are not redirected to another connected monitor or to Primary. Windows remains responsible for their temporary placement.
- Resolution changes adapt coordinates only on the same physical monitor. Unknown, missing, or ambiguous monitor identities are skipped safely rather than guessed.
- Older v0.7.5 layouts remain readable; their saved GDI display names are used only as a compatibility fallback when the new physical identity is not present in the old snapshot.
- Icon layout files now use schema version 4. Existing layout variants are preserved when new topology baselines are saved.

### Windows integration
- Windows remains responsible for Primary-display selection and its native icon movement.
- DeskRealm preserves per-monitor positions and does not change Auto Arrange, display settings, or monitor order.

### v0.7.5 — Internal pre-release candidate (superseded by v0.8.3)

Internal pre-release milestone; not separately published.

### Fixed
- Every icon save and restore now targets the Windows Primary monitor, including exact-topology restores. Older snapshots that placed icons on secondary monitors are mapped by their relative position onto the current Primary monitor.
- Layout saves and locked-layout merges normalize all icon coordinates to the current Primary monitor and preserve the saved icon collection order; no coordinate-based sorting is applied.
- The Primary monitor is required to be unambiguous. If Windows reports zero or multiple Primary monitors, DeskRealm refuses to guess and leaves the saved layout untouched.
- Explorer Auto Arrange is checked before icon capture and restore. If it is enabled, DeskRealm refuses to save/apply a custom layout instead of allowing Windows to silently reorder icons. DeskRealm does not toggle this Windows setting.

### Wallpaper
- Existing per-virtual-desktop static wallpaper assignment remains keyed by each Windows virtual-desktop GUID. Each realm can retain its own managed image copy and apply it when that realm becomes active.
- Live/animated wallpaper playback is not provided by DeskRealm; its wallpaper feature uses Windows static desktop backgrounds.



### v0.7.4 — Internal pre-release candidate (superseded by v0.8.3)

Internal pre-release milestone; not separately published.

### Fixed
- Display topology keys no longer depend on volatile Windows GDI labels such as `DISPLAY1` and `DISPLAY2`; monitor geometry is compared in deterministic order.
- Existing v0.7.3 layout variants remain compatible when Windows renumbers monitors.
- Best-effort layout adaptation now uses the saved source topology and screen geometry before considering GDI names.
- Layout snapshots with coordinates outside their recorded virtual display bounds are ignored, and new invalid captures are not allowed to overwrite a valid saved layout.
- Icon restore verification rechecks the complete icon set across multiple stable samples so late Explorer reflow cannot silently move an icon after an early successful check.

### Safety
- Invalid captures preserve the previous saved layout instead of replacing it with off-screen coordinates.
- Existing realm assignments, desktop folders, and unrelated saved topology variants remain unchanged.



## v0.7.0 — Realm Studio: Your Windows Workspaces, Made Visible

Released: 2026-06-25

DeskRealm v0.7.0 is the Realm Studio release: a full WinUI 3 rework that turns every virtual desktop into a visible workspace card. Users can now switch realms, preview or stage wallpapers, edit hotkeys inline, control realm protection and choose their default startup workspace directly from the dashboard.

### Added

- Automation **Start minimized** preference: users can choose notification-area launch or an immediately visible Realm Studio window, independently from Windows Run-key startup.
- **Realm Studio:** a WinUI 3 dashboard where every realm card is a direct control surface for wallpapers, hotkeys, protection, default startup behavior, layout variants and archive-resolution choices.
- Explicit virtual-desktop rename application policy: ask, restart Explorer now, or apply on next reboot.
- Tray re-registration after Explorer recreates the notification area.
- Direct realm-card actions for wallpaper preview/draft/save, inline hotkey capture/reset/save, lock/unlock and default-realm selection — without reopening a separate settings route for each action.
- Two-way wallpaper experience: Realm Studio imports a readable Windows per-desktop assignment when it differs from the managed preview, while a preview edit remains a draft until the user explicitly saves it.
- Explicit in-app DeskRealm restart recovery, including `dotnet run` development-host support.

### Changed

- Advanced configuration to schema v18. Existing installs retain the prior notification-area launch behavior; first-run setup remains visible.
- Realm lock glyphs now represent the current state (`🔒` locked, `🔓` unlocked), while tooltips state the explicit next action.
- Replaced candidate-specific repair manifests and source-text preflight scripts with a conventional restore → build → publish workflow.
- Simplified local scripts, GitHub Actions and repository documentation around a fresh-extraction workflow.
- Completed a post-reset codebase audit: removed retired v0.6 config switches and number-based realm fallbacks, dead runtime/UI wrappers, unused layout snapshot display metadata and obsolete WinForms compile exclusions.
- Advanced configuration to schema v16. Windows-aware GUID hotkey migration now runs before later schema migrations; the legacy `desktopHotkeys` payload is removed after successful GUID binding.
- Moved completed development TODOs from the repository root into `docs/history/`.
- Realm-card icon counts now describe the saved layout for the current display topology instead of the historical total across all variants.
- Realm-card **Activate** wording is now **Switch**.
- Advanced configuration to schema v17 and established one deterministic default-realm invariant.
- Debounced Explorer/Registry-driven Realm Studio refreshes and prevented an active inline hotkey capture from being discarded by a card refresh.

### Fixed

- Fixed `Prepare-GitHubRelease.ps1` parsing in Windows PowerShell 5.1 when validating the Unicode em dash in the titled `v0.7.0` CHANGELOG header. The helper now constructs the separator at runtime and keeps executable PowerShell sources ASCII-only.
- Polished reusable hotkey capture: the VCard editor now gives the field its full width, keeps long instructions in a tooltip, and provides a dedicated **Reset / 💾 / ×** action row.
- Fixed inline VCard hotkey capture requiring a second pencil click. The active capture is now marked before global-hotkey suspension can schedule a dashboard refresh, so the first click renders and focuses `Waiting input...` on the live VCard.
- Fixed a Realm Studio direct-controls compile regression: `RealmEditorModal` now receives the raw nullable realm hotkey from `RealmCardViewModel`, rather than referencing a missing member.
- Prevented a false `snapshot failed` / `Desktop 1` duplicate-realm diagnostic after an explicit Explorer restart. DeskRealm now retains confirmed desktop labels per GUID during shell metadata rebuild and retires stale assignments from desktops removed outside the app.
- Canonicalized persisted assignment GUID keys before runtime reconciliation so mixed GUID formatting cannot create duplicate mappings for one Windows desktop.
- Native Desktop realm edits preserve the physical Desktop folder.
- Unchanged realm names no longer trigger a rename mutation.
- Live name conflicts are separated from archived realm reuse choices.
- Realm/variant protection now reports parent inheritance explicitly and preserves individual variant lock choices when a realm lock is toggled.
- Wallpaper preview no longer depends solely on images selected through DeskRealm.

## v0.6.0 — Adaptive performance pipeline

### Added
- Added registry-driven virtual desktop change monitoring with explicit primary-observer failure reporting.
- Added one serialized background execution lane shared by tray, hotkeys, registry reconciliation and main-window switch/save/restore/lock actions so the WinForms UI remains responsive and state mutations cannot race.
- Added physical modifier release detection before DeskRealm emits virtual desktop navigation input.
- Added per-step virtual desktop GUID confirmation for direct desktop hotkeys.
- Added a parallel hotkey transaction pipeline: after the source layout is saved and modifiers are released, Windows navigation and destination realm loading/restoration start together.
- Added a persistent STA icon-layout worker with a strict GUID-correlated JSON-lines protocol over BOM-free UTF-8.
- Added adaptive Shell-view readiness checks requiring exact target-realm membership before icon restore starts.
- Added adaptive icon-position verification and progress-based reapplication.
- Added `[PERF]` phase timings and coalesced registry-notification diagnostics.
- Added a release-control validation document summarizing package, documentation, versioning and remaining Windows checks.
- Added `VERSION.txt` and a pinned .NET 10 SDK policy through `global.json`.

### Changed
- Migrated the source project from .NET 8 to .NET 10 / C# 14 while preserving self-contained `win-x64` release output.
- Replaced periodic virtual desktop polling with registry notifications.
- Replaced fixed switch, settle and retry delays with state confirmation and bounded adaptive backoff.
- Reused one icon worker for the session instead of starting one process per save or restore.
- Changed direct hotkeys so the pre-resolved destination realm no longer waits for the final navigation GUID before its Known Folder, Shell notification and adaptive layout restore begin.
- Replaced the global Shell broadcast refresh with a targeted directory notification.
- Deferred hidden-window UI refresh until the DeskRealm window is opened again.
- Config schema advanced to version `11`; retired timing fields are removed during migration.
- WinForms custom-control properties now declare explicit designer serialization behavior required by current analyzers.
- Documentation now includes a clear v0.6.0 performance-gains section for users and reviewers.

### Fixed
- Fixed reboot/logon recovery when Windows starts DeskRealm while the Desktop Known Folder already points to the current realm. The first reconciliation now performs one adaptive layout restore instead of returning early with `Already on`, so Explorer startup compaction cannot silently become the visible session layout.
- Fixed confirmation-gated manual save on locked layouts/realms so it replaces only the exact active display-topology variant. A dedicated worker command preserves and fingerprints every non-current variant before and after JSON serialization; the write is refused if another variant changes.
- Removed silent oldest-variant eviction when a 25th topology would be created. DeskRealm now requires explicit deletion of an obsolete variant instead of modifying unrelated saved layouts.
- Prevented a changing Explorer Desktop view from aborting startup layout persistence with `E_BOUNDS` / `E_CHANGED_STATE`; visible PIDLs are now enumerated through `IFolderView::Items` / `IEnumIDList`, and transient view invalidation is retried inside the existing adaptive readiness deadline.
- Prevented a two-or-more-desktop jump from disabling layout persistence when `IFolderView::GetItemPosition` returns transient `E_FAIL` while Explorer replaces the active view. `E_FAIL` is retried only inside the automatic transition-aware restore path; manual save/restore operations remain strict.
- Prevented UTF-8 BOM bytes from contaminating the first persistent-worker JSON command.
- Prevented Explorer's partially transitioned icon list from being accepted as the target realm.
- Prevented registry notification storms from scheduling/logging one reconciliation per raw signal.
- Preserved the existing branded icon, onboarding, hotkey capture, variant deletion and multi-display metadata while replacing the fragile runtime path.

### Safety
- Hotkey navigation and target preparation join at a final GUID barrier. If Windows lands on another desktop, DeskRealm explicitly discards the speculative target and restores the realm/layout of the desktop actually active before reporting the mismatch.
- No silent fallback to polling or worker restarts is introduced.
- A worker/protocol/restore failure disables icon persistence for the current session and reports the degraded state explicitly; desktop realm switching remains alive.
- Existing realm, layout and exact topology-variant locks remain enforced.
- Manual overwrite confirmation authorizes only the current topology variant; it never authorizes bulk replacement or implicit eviction of other variants.

## v0.5.9 — First-run UX, modern UI and layout controls

### Added
- Added the main DeskRealm window, opened from the tray or tray icon double-click, while keeping the default runtime tray-first.
- Added first-run onboarding inside the main window so fresh installs explain DeskRealm before the first automatic Desktop switch.
- Added a safe first-run choice to associate the original Windows Desktop with one realm without moving files.
- Added a skip path that creates `DeskRealm - Original Desktop.lnk` shortcuts inside managed realms so the original Desktop remains easy to find.
- Added a modern dark/cyan DeskRealm UI shell with custom navigation, rounded cards, custom buttons, status pills and dark in-app window chrome.
- Added the DeskRealm `DR` logo as the compiled executable icon, tray notification icon and main window icon.
- Added UI access to the main tray actions: refresh, sync names, save/restore icon layout, restore original Desktop, startup toggle, open realms/config/logs and quit.
- Added capture-based hotkey fields in the **Hotkeys** tab. Click a field, hold one or two modifiers, then press the main key to record the shortcut.
- Added the dedicated **Icon Layout** tab with collapsible realm rows and child rows for saved display-topology layout variants.
- Added layout locks, realm locks and variant locks from the UI.
- Added locked-layout autosave merge mode: existing icon positions stay protected, while newly added icons can be captured once.
- Added confirmation-gated manual overwrite for locked layouts.
- Added confirmation-gated `Delete` for saved layout variants. Deleting a variant removes only DeskRealm layout metadata, never Desktop files or icons.

### Changed
- Closing the DeskRealm window with the cross now hides it back to the tray. **Quit DeskRealm** is the explicit app exit.
- Default desktop hotkeys now avoid common Windows/app conflicts: desktop 1-4 use `Win+Shift+X`, `Win+Shift+C`, `Win+Shift+B`, `Win+Shift+N`.
- Existing customized hotkeys are preserved during migration; only untouched legacy defaults are replaced.
- `enabled` is now presented as **Enable realm switching automation**. When disabled, automatic realm switching and DeskRealm desktop hotkeys are paused without deleting data.
- Hotkey capture now stops immediately on the first non-modifier key. Releasing only modifier keys cancels capture and restores the previous value.
- The **Icon Layout** tab now shows saved `variants` from each layout JSON file instead of a single combined layout row.
- Variant rows show each persisted display working area separately using `DisplayX.workingWidth` / `DisplayX.workingHeight`, with `✅` marking the primary display.
- Config version is now `10`, adding lock dictionaries for layouts, realms and exact layout variants.
- Realm locks are stored by normalized realm path so the lock applies to every desktop/layout assigned to that realm.
- Variant locks are stored as `{virtual-desktop-guid}|{display-topology-key}`.
- DeskRealm public UI strings remain English.
- The tray icon now loads the embedded application icon from the compiled executable instead of the generic Windows application icon.

### Fixed
- Fixed ambiguous pause behavior where DeskRealm desktop hotkeys could still switch realms while DeskRealm was disabled.
- Fixed hotkey capture so later modifier keys cannot be appended after a main key has already been recorded.
- Fixed modifier-only capture attempts so they cancel cleanly when modifiers are released.
- Fixed visual artifacts around custom buttons by replacing native `Button` rendering with a pure owner-painted control.
- Fixed clipped text, clipped child-row borders and residual WinForms repaint artifacts in the modern UI.
- Fixed the bright native title bar by replacing it with custom dark in-app chrome.
- Fixed nullable WinForms font construction warnings in the Windows release build.

### Safety
- The first automatic Desktop switch is delayed until the first-run decision is completed.
- First-run onboarding no longer moves Desktop files. Association points the selected realm to the original Desktop path.
- Shortcut creation failures are explicit and do not silently complete onboarding.
- Locked layouts refuse silent overwrite. Autosave can only merge new icons; full overwrite requires confirmation.
- Locked realms protect all child layout variants assigned to that realm and disable child destructive actions.
- Variant deletion is scoped to DeskRealm metadata and requires confirmation.

### Documentation
- Updated README, CHANGELOG, release notes, patch notes, installation, configuration, architecture, safety, smoke test, TODO and technical audit for the full `v0.5.8` -> `v0.5.9` delta.
- Documented the branded executable/tray icon integration in the release documentation.

## v0.5.8 — Safe first-run Desktop association

### Fixed
- Reworked first-run onboarding so DeskRealm no longer moves files from the original Windows Desktop into a managed realm folder.
- The selected virtual desktop realm now points directly to the original Desktop folder, preserving the normal Desktop when DeskRealm is closed or disabled.
- Added absolute-path realm assignments so a realm can safely use an existing external folder such as the original Desktop.
- Prevented duplicate assignment of the original Desktop path to multiple virtual desktops.

### Changed
- The first-run wizard now describes the safe association model instead of file migration.
- Config migration v6 disables the legacy `initialDesktopImportMoveFiles` flag.
- Documentation, installation notes, safety notes and release process now describe the no-move onboarding model.

### Safety
- DeskRealm must not silently move user Desktop files during onboarding. Existing files remain in the original Desktop folder.

## v0.5.7 — First-run Desktop import wizard

### Added
- Added a first-run Desktop import wizard for new installations.
- The wizard can assign the current Windows Desktop to a chosen virtual desktop realm before the first automatic switch.
- Superseded by v0.5.8: the wizard no longer moves Desktop files; it now links the selected realm to the original Desktop path.
- The wizard can optionally save the currently visible icon positions as that realm's initial layout.
- Added strict conflict checks for initial import: no silent overwrite, no hidden merge, and `desktop.ini` / DeskRealm's own realms root are skipped.
- Added config version `5` with first-run import settings.

### Changed
- Existing upgraded installations are marked as import-completed during migration so the wizard does not unexpectedly interrupt users after an update.
- Documentation, release notes, smoke tests and release checklist now describe the v0.5.7 onboarding flow while retaining the validated v0.5.6 icon layout engine.

### Notes
- The icon layout engine remains the v0.5.6-stabilized model: display-topology variants, DPI/scale awareness, delayed/verified restore, and Shell identity fallback for repeated shortcuts.

## v0.5.6 — Shell identity fallback for repeated icons

- Stores Shell display/parsing identity metadata for desktop icons in addition to the PIDL-derived key.
- Restores icons through exact PIDL first, then falls back to secondary Shell identity matching when Explorer exposes the same shortcut with a different PIDL after a realm/display transition.
- Adds explicit fallback-match logs so icons like browser shortcuts can be diagnosed by human-readable names instead of only `Desktop item #...` placeholders.
- Keeps the existing anti-contamination and verified restore logic from v0.5.4/v0.5.5.

## v0.5.5 — Verified chunked icon placement

- Applies icon positions in smaller chunks instead of one large Shell batch.
- Verifies actual icon positions after restore and retries only icons that did not move.
- Keeps `SVSI_NOTAKEFOCUS` during placement to reduce Shell focus side effects.
- Adds logs for unresolved icons after restore verification so persistent identity issues can be diagnosed without silent fallback.

## v0.5.4 — Deferred switch restore and batched icon placement

- Deferred icon layout restore after a desktop switch so Explorer has time to finish showing the target realm before DeskRealm moves icons.
- Added a pending-restore save guard that refuses icon saves while a switch restore is waiting, preventing transient previous-realm icons from contaminating the target realm layout.
- Added restore retries after switch to stabilize icons if Explorer reflows shortly after the first placement pass.
- Changed icon restore to position all matching icons in a single batched `IFolderView.SelectAndPositionItems` call instead of moving icons one by one.
- Added config migration v4 for switch restore delay and retry settings.

## v0.5.3 — Display topology aware icon layouts

- Added display topology variants for icon layouts, keyed by active monitor set, virtual bounds, resolution, orientation and effective DPI / scale.
- Added per-icon screen-relative metadata so best-effort restores can adapt positions when resolution or scale changes.
- Added a display topology save guard that skips saves while monitor/resolution/DPI changes are settling.

## v0.5.2 — Icon layout persistence

- Added per-desktop icon layout save/restore.
- Added isolated icon-layout worker process for Shell/COM resilience.
- Added manual tray actions to save and restore icon layouts.

## v0.5.1 — Release automation and tray polish

- Added release helper and GitHub release workflow documentation.
- Added tray actions for startup, logs/config access and safer runtime control.

## v0.5.0 — First public open-source release

- Initial public DeskRealm release.
- Per-Windows-virtual-desktop Desktop folder switching.
- Realm folder creation, assignment and Task View name sync.
- Tray-first Windows utility model.

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
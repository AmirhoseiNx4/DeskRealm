using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DeskRealm.App.Services;

internal sealed class DesktopSwitchService
{
    private readonly RealmConfigService _configService;
    private readonly KnownFolderService _knownFolder;
    private readonly VirtualDesktopRegistryService _virtualDesktop;
    private readonly ShellRefreshService _shellRefresh;
    private readonly IconLayoutWorkerClientService _iconLayouts;
    private readonly VirtualDesktopNavigatorService _navigator;
    private readonly KeyboardInputService _keyboard;
    private readonly WallpaperService _wallpapers;
    private readonly FileLogger _logger;

    private RealmConfig? _config;
    private Guid? _lastDesktopId;
    private string _lastMessage = "Initialized.";
    private DateTimeOffset _lastSwitchAt = DateTimeOffset.MinValue;
    private string? _lastDisplayTopologyKey;
    private bool _displayTopologyRestorePending;
    private bool _startupRealmRestorePending = true;
    private bool _iconLayoutsDisabledForSession;
    private string? _iconLayoutsDisabledReason;
    private Guid? _shellReadinessRetryDesktopId;
    private string? _shellReadinessRetryRealmPath;
    private DateTimeOffset _shellReadinessRetryNotBefore = DateTimeOffset.MinValue;
    private int _shellReadinessRetryAttempt;
    private readonly HashSet<Guid> _provisionalDesktopNameSyncWarnings = [];

    private const int MaximumShellReadinessRecoveryAttempts = 3;

    /// <summary>
    /// Raised only after Explorer has explicitly failed the bounded readiness gate. The runtime
    /// schedules the retry through its existing serialized reconciliation lane.
    /// </summary>
    public event Action<TimeSpan>? IconLayoutRecoveryScheduled;

    public DesktopSwitchService(
        RealmConfigService configService,
        KnownFolderService knownFolder,
        VirtualDesktopRegistryService virtualDesktop,
        ShellRefreshService shellRefresh,
        IconLayoutWorkerClientService iconLayouts,
        VirtualDesktopNavigatorService navigator,
        KeyboardInputService keyboard,
        WallpaperService wallpapers,
        FileLogger logger)
    {
        _configService = configService;
        _knownFolder = knownFolder;
        _virtualDesktop = virtualDesktop;
        _shellRefresh = shellRefresh;
        _iconLayouts = iconLayouts;
        _navigator = navigator;
        _keyboard = keyboard;
        _wallpapers = wallpapers;
        _logger = logger;
    }

    public RealmConfig Config => _config ?? throw new InvalidOperationException("Config not initialized.");

    public string IconLayoutRuntimeStatus
    {
        get
        {
            if (_iconLayoutsDisabledForSession)
            {
                return "DISABLED UNTIL RESTART — " + _iconLayoutsDisabledReason;
            }

            if (_shellReadinessRetryDesktopId.HasValue)
            {
                if (_shellReadinessRetryNotBefore == DateTimeOffset.MaxValue)
                {
                    return "EXPLORER RECOVERY PAUSED — bounded retry budget exhausted; use Refresh after Explorer settles.";
                }

                var until = _shellReadinessRetryNotBefore == DateTimeOffset.MinValue
                    ? "pending"
                    : _shellReadinessRetryNotBefore.ToLocalTime().ToString("HH:mm:ss");
                return $"EXPLORER SETTLING — recovery retry {_shellReadinessRetryAttempt}/{MaximumShellReadinessRecoveryAttempts} scheduled ({until})";
            }

            return "Active";
        }
    }

    public void Initialize()
    {
        var currentDesktopPath = _knownFolder.GetDesktopPath();
        _config = _configService.LoadOrCreate(currentDesktopPath);

        if (Config.IconLayoutDisplayTopologyGuardEnabled)
        {
            var topology = DisplayTopologyService.Capture();
            _lastDisplayTopologyKey = topology.Key;
            _logger.Info($"Initial display topology captured: {topology.Key} ({topology.Screens.Count} screen(s), virtual={topology.VirtualBoundsWidth}x{topology.VirtualBoundsHeight}).");
        }

        if (Config.RejectOneDriveDesktop && ContainsOneDriveSegment(Config.OriginalDesktopPath!))
        {
            throw new InvalidOperationException(
                "Original Desktop detected under OneDrive. DeskRealm rejects this mode by default. " +
                "Disable rejectOneDriveDesktop only if you explicitly want to assume this risk.");
        }

        Directory.CreateDirectory(Config.RealmsRoot!);

        // Configuration migrations that bind number-based legacy data to Windows GUIDs
        // must complete before any realm path mutation can save the config.
        MigrateConfigV12RealmMetadata();
        MigrateConfigV13RealmStudioMetadata();
        MigrateConfigV14AdaptiveRecoveryDefaults();
        MigrateConfigV15RealmRenameApplyMode();
        MigrateConfigV16CanonicalRealmModel();
        MigrateConfigV17DirectControlDefaults();
        MigrateConfigV18StartupVisibility();
        MigrateConfigV19DeletedDesktopBackupPolicy();
        MigrateConfigV20RealmsRootLocation();

        // A desktop can be removed through Win+Tab while DeskRealm is not running. Back up
        // its folder/layout/wallpaper to Documents before retiring the old assignment, so a
        // newly-created desktop with the same visible name receives a fresh folder and layout.
        var liveDesktops = _virtualDesktop.GetVirtualDesktops();
        RetireStaleRealmMetadata(liveDesktops);
        SyncAllRealmFolderNames(createIfMissing: true, reswitchCurrentDesktop: false);
        EnsureSingleDefaultRealm(liveDesktops);

        _lastMessage = "Config loaded.";
        _logger.Info($"Original Desktop: {Config.OriginalDesktopPath}");
        _logger.Info($"Realms root: {Config.RealmsRoot}");
        _logger.Info("Realm names follow Win+Tab and native wallpapers are always applied for configured realms.");
        _logger.Info($"Icon layout persistence: {Config.IconLayoutPersistenceEnabled}");
        _logger.Info("Icon layouts are saved on confirmed DeskRealm hotkey transitions, manual save, lock merge and exit restore; legacy periodic polling is retired.");
        _logger.Info($"Icon layout worker timeout: {Config.IconLayoutWorkerTimeoutMs} ms");
        _logger.Info($"Adaptive Shell readiness timeout: {Config.ShellViewReadyTimeoutMs} ms");
        _logger.Info($"Adaptive icon verification timeout: {Config.IconLayoutRestoreVerificationTimeoutMs} ms");
        _logger.Info("Startup layout recovery: the first matching realm is restored once even when the Desktop Known Folder already targets it.");
        _logger.Info("Explorer readiness timeout is a visible bounded recovery state: automatic layout retry is scheduled without disabling the session; worker/protocol/config failures remain strict.");
        _logger.Info($"Realm hotkeys: {Config.DesktopHotkeysEnabled} / {string.Join(", ", Config.RealmHotkeys.Select(p => $"{p.Key}={p.Value}"))}");
        _logger.Info(
            $"Hotkey adaptive timing: modifierReleaseTimeout={Config.HotkeyModifierReleaseTimeoutMs} ms, " +
            $"stepConfirmationTimeout={Config.DesktopStepConfirmationTimeoutMs} ms");
    }

    public void Tick()
    {
        if (_config is null)
        {
            Initialize();
        }

        // Reconcile deleted Windows desktops even while automation is paused. This is
        // data-retirement work, not a desktop-switch action.
        var liveDesktops = _virtualDesktop.GetVirtualDesktops();
        RetireStaleRealmMetadata(liveDesktops);

        if (!Config.Enabled)
        {
            _lastMessage = "DeskRealm paused.";
            return;
        }

        var current = _virtualDesktop.GetCurrentVirtualDesktop();
        var realmPath = ResolveRealmPath(current, createIfMissing: true);
        var currentKnownDesktop = _knownFolder.GetDesktopPath();
        TrackDisplayTopology("tick");

        if (TryRunScheduledShellReadinessRecovery(current, realmPath))
        {
            return;
        }

        if (_lastDesktopId.HasValue &&
            _lastDesktopId.Value == current.Id &&
            string.Equals(currentKnownDesktop, realmPath, StringComparison.OrdinalIgnoreCase))
        {
            RestoreIconLayoutAfterDisplayTopologyChange(current, realmPath);
            return;
        }

        SwitchTo(current, realmPath);
    }

    public void SwitchNow()
    {
        if (_config is null)
        {
            Initialize();
        }

        EnsureDeskRealmEnabledForOperation("Refresh now");

        var current = _virtualDesktop.GetCurrentVirtualDesktop();
        var realmPath = ResolveRealmPath(current, createIfMissing: true);
        SwitchTo(current, realmPath, force: true);
    }

    /// <summary>
    /// Switches by the Windows virtual-desktop GUID. This is the canonical Realm Studio
    /// route: UI cards and direct realm hotkeys do not depend on mutable Win+Tab order.
    /// </summary>
    public void SwitchToDesktop(Guid targetDesktopId)
    {
        if (_config is null)
        {
            Initialize();
        }

        if (targetDesktopId == Guid.Empty)
        {
            throw new InvalidOperationException("Cannot switch to an empty Windows virtual-desktop GUID.");
        }

        EnsureDeskRealmEnabledForOperation($"realm switch to {targetDesktopId:B}");

        var desktops = _virtualDesktop.GetVirtualDesktops();
        var target = desktops.FirstOrDefault(d => d.Id == targetDesktopId)
            ?? throw new InvalidOperationException($"Virtual desktop {targetDesktopId:B} no longer exists. DeskRealm will never retarget a hotkey by name or position.");

        var current = _virtualDesktop.GetCurrentVirtualDesktop();
        if (current.Id == target.Id)
        {
            var currentRealmPath = ResolveRealmPath(current, createIfMissing: true);
            SwitchTo(current, currentRealmPath, force: false);
            _lastMessage = $"Realm switch ignored: already on desktop #{target.Number} {target.Name}.";
            _logger.Info(_lastMessage);
            return;
        }

        var operation = Stopwatch.StartNew();
        var targetRealmPath = ResolveRealmPath(target, createIfMissing: true);
        _logger.Info(
            $"[PERF] realm GUID preflight complete: target=#{target.Number} {target.Id:B}, realm={targetRealmPath}, " +
            $"elapsed={operation.Elapsed.TotalMilliseconds:0.0} ms.");

        SaveIconLayoutForKnownDesktopIfRealm(_knownFolder.GetDesktopPath(), "realm-guid-pre-navigation-save");
        _keyboard.WaitForNavigationModifiersReleased(Config.HotkeyModifierReleaseTimeoutMs);

        _logger.Info(
            $"Realm GUID parallel transaction starting: source=#{current.Number} {current.Id:B}, " +
            $"target=#{target.Number} {target.Id:B}, realm={targetRealmPath}.");

        using var startGate = new ManualResetEventSlim(false);
        var navigationTask = Task.Run(() =>
        {
            startGate.Wait();
            return _navigator.NavigateByNumber(current, target, desktops, Config.DesktopStepConfirmationTimeoutMs);
        });
        var targetPreparationTask = Task.Run(() =>
        {
            startGate.Wait();
            return ApplyRealmTargetWithoutSourceSave(target, targetRealmPath, "realm-guid-parallel-target");
        });

        var parallelWatch = Stopwatch.StartNew();
        startGate.Set();
        try
        {
            Task.WhenAll(navigationTask, targetPreparationTask).GetAwaiter().GetResult();
        }
        catch
        {
            // The final GUID barrier below observes both bounded branches and reconciles explicitly.
        }
        parallelWatch.Stop();

        var navigationError = GetTaskFailure(navigationTask);
        var preparationError = GetTaskFailure(targetPreparationTask);
        var preparationReady = targetPreparationTask.Status == TaskStatus.RanToCompletion && targetPreparationTask.Result;
        var actual = _virtualDesktop.GetCurrentVirtualDesktop();

        _logger.Info(
            $"[PERF] realm GUID barrier reached: expected=#{target.Number} {target.Id:B}, " +
            $"actual=#{actual.Number} {actual.Id:B}, navigationCompleted={navigationTask.Status == TaskStatus.RanToCompletion}, " +
            $"targetPrepared={preparationReady}, elapsed={parallelWatch.Elapsed.TotalMilliseconds:0.0} ms.");

        if (actual.Id == target.Id)
        {
            if (!preparationReady)
            {
                var speculativeFailure = preparationError?.Message ?? "target preparation returned a degraded result";
                _logger.Warn($"Realm target GUID confirmed but parallel target preparation did not complete cleanly: {speculativeFailure}. Performing final reconciliation.");
                preparationReady = ApplyRealmTargetWithoutSourceSave(target, targetRealmPath, "realm-guid-final-target-reconcile");
            }

            CommitRealmState(target);
            operation.Stop();
            if (!preparationReady && !IsShellReadinessRecoveryPendingFor(target.Id))
            {
                throw new InvalidOperationException(
                    $"Windows reached desktop #{target.Number} {target.Name}, but its target realm layout could not be restored. " +
                    $"Icon layout persistence is disabled for this session. Reason: {_iconLayoutsDisabledReason}");
            }

            if (!preparationReady)
            {
                _logger.Warn(
                    $"Windows reached desktop #{target.Number} {target.Name}; Explorer is still settling its target view. " +
                    "DeskRealm kept the realm switch and scheduled an explicit layout recovery retry.");
            }

            if (navigationError is not null)
            {
                _logger.Warn($"Realm navigation reported an intermediate confirmation error, but the final GUID barrier confirmed the requested target: {navigationError.Message}");
            }

            _lastMessage = preparationReady
                ? $"Realm switch -> desktop #{target.Number} {target.Name}."
                : $"Realm switch -> desktop #{target.Number} {target.Name}; Explorer layout recovery is pending.";
            _logger.Info(_lastMessage);
            _logger.Info($"[PERF] realm GUID switch complete: target=#{target.Number}, elapsed={operation.Elapsed.TotalMilliseconds:0.0} ms.");
            return;
        }

        var actualRealmPath = ResolveRealmPath(actual, createIfMissing: true);
        _logger.Warn(
            $"Realm GUID navigation mismatch: expected desktop #{target.Number} {target.Id:B}, " +
            $"but Windows confirmed #{actual.Number} {actual.Id:B}. Discarding prepared target realm and compensating to {actualRealmPath}.");

        var compensationReady = ApplyRealmTargetWithoutSourceSave(actual, actualRealmPath, "realm-guid-navigation-mismatch-compensation");
        CommitRealmState(actual);
        operation.Stop();
        _lastMessage = compensationReady
            ? $"Realm GUID mismatch compensated to desktop #{actual.Number} {actual.Name}."
            : IsShellReadinessRecoveryPendingFor(actual.Id)
                ? $"Realm GUID mismatch reached desktop #{actual.Number} {actual.Name}; Explorer layout recovery is pending."
                : $"Realm GUID mismatch reached desktop #{actual.Number} {actual.Name}; realm selected but icon persistence is disabled.";
        _logger.Warn(_lastMessage);

        var navigationDetail = navigationError is null ? "no navigation exception" : navigationError.Message;
        var preparationDetail = preparationError is null ? "target preparation completed" : preparationError.Message;
        var compensationDetail = compensationReady
            ? "the actual desktop realm was restored and verified"
            : IsShellReadinessRecoveryPendingFor(actual.Id)
                ? "the actual desktop realm is active and Explorer readiness recovery was explicitly scheduled"
                : "the actual desktop folder was selected, but icon persistence is disabled for this session";

        if (compensationReady)
        {
            _logger.Warn(
                $"Realm GUID navigation did not reach desktop #{target.Number} {target.Name}. " +
                $"Windows ended on #{actual.Number} {actual.Name}; {compensationDetail}. " +
                $"Navigation: {navigationDetail}. No blocking recovery action is needed.");
            return;
        }

        if (IsShellReadinessRecoveryPendingFor(actual.Id))
        {
            _logger.Warn(
                $"Realm GUID navigation ended on #{actual.Number} {actual.Name}; {compensationDetail}. " +
                $"Navigation: {navigationDetail}. The serialized Explorer recovery retry remains pending.");
            return;
        }

        throw new InvalidOperationException(
            $"DeskRealm realm transaction did not reach desktop #{target.Number} {target.Name}. " +
            $"Windows ended on desktop #{actual.Number} {actual.Name}; {compensationDetail}. " +
            $"Navigation: {navigationDetail}. Target preparation: {preparationDetail}.");
    }

    public RealmProfile GetRealmProfile(Guid desktopId)
    {
        EnsureInitialized();
        var key = ToConfigGuidKey(desktopId);
        if (!Config.RealmProfiles.TryGetValue(key, out var profile))
        {
            return new RealmProfile();
        }

        return new RealmProfile
        {
            IsFavorite = profile.IsFavorite,
            ActivateOnDeskRealmStartup = profile.ActivateOnDeskRealmStartup
        };
    }

    public string? GetRealmHotkey(Guid desktopId)
    {
        EnsureInitialized();
        return Config.RealmHotkeys.TryGetValue(ToConfigGuidKey(desktopId), out var hotkey) ? hotkey : null;
    }

    public RealmWallpaper? GetRealmWallpaper(Guid desktopId)
    {
        EnsureInitialized();
        if (!Config.RealmWallpapers.TryGetValue(ToConfigGuidKey(desktopId), out var wallpaper)) return null;
        return new RealmWallpaper
        {
            ManagedPath = wallpaper.ManagedPath,
            SourceFileName = wallpaper.SourceFileName,
            UpdatedAt = wallpaper.UpdatedAt
        };
    }

    /// <summary>
    /// Reconciles the wallpaper Windows currently records for this virtual-desktop GUID.
    /// Importing is one-way Windows → managed DeskRealm asset; this inspection never
    /// applies a wallpaper, changes the active desktop or restarts Explorer.
    /// </summary>
    public RealmWallpaperSyncResult SynchronizeRealmWallpaperFromWindows(Guid desktopId)
    {
        EnsureInitialized();
        _ = FindVirtualDesktopOrThrow(desktopId);
        var configKey = ToConfigGuidKey(desktopId);
        Config.RealmWallpapers.TryGetValue(configKey, out var existing);
        var nativePath = _wallpapers.TryGetNativeAssignment(desktopId);

        if (string.IsNullOrWhiteSpace(nativePath))
        {
            if (existing is not null && File.Exists(existing.ManagedPath))
            {
                return new RealmWallpaperSyncResult(
                    existing,
                    existing.ManagedPath,
                    string.IsNullOrWhiteSpace(existing.SourceFileName) ? Path.GetFileName(existing.ManagedPath) : existing.SourceFileName,
                    "DeskRealm wallpaper metadata is available; Windows did not expose a per-desktop Registry value during this refresh.",
                    true,
                    false);
            }

            return RealmWallpaperSyncResult.NoWallpaper;
        }

        if (!File.Exists(nativePath))
        {
            _logger.Warn($"Windows wallpaper Registry value is unreadable for {desktopId:B}: '{nativePath}'. DeskRealm will not replace it silently.");
            return new RealmWallpaperSyncResult(
                existing,
                string.Empty,
                Path.GetFileName(nativePath),
                "Windows wallpaper detected — preview unavailable because the referenced file cannot be read.",
                false,
                false);
        }

        if (existing is not null && File.Exists(existing.ManagedPath) && _wallpapers.RefersToSameImage(existing.ManagedPath, nativePath))
        {
            return new RealmWallpaperSyncResult(
                existing,
                existing.ManagedPath,
                string.IsNullOrWhiteSpace(existing.SourceFileName) ? Path.GetFileName(nativePath) : existing.SourceFileName,
                "Windows wallpaper is synchronized with DeskRealm.",
                true,
                false);
        }

        var imported = _wallpapers.ImportManagedCopy(desktopId, nativePath);
        Config.RealmWallpapers[configKey] = imported;
        _configService.Save(Config);
        _lastMessage = $"Windows wallpaper imported into DeskRealm for {desktopId:B}.";
        _logger.Info($"{_lastMessage} native='{nativePath}', managed='{imported.ManagedPath}'.");
        return new RealmWallpaperSyncResult(
            imported,
            imported.ManagedPath,
            imported.SourceFileName,
            "Windows wallpaper imported into DeskRealm and preview refreshed.",
            true,
            true);
    }

    public void SetRealmWallpaper(Guid desktopId, string sourcePath)
    {
        EnsureInitialized();
        _ = FindVirtualDesktopOrThrow(desktopId);
        var wallpaper = _wallpapers.ImportManagedCopy(desktopId, sourcePath);
        _wallpapers.PersistNativeAssignment(desktopId, wallpaper);
        Config.RealmWallpapers[ToConfigGuidKey(desktopId)] = wallpaper;
        _configService.Save(Config);

        if (_virtualDesktop.GetCurrentVirtualDesktop().Id == desktopId)
        {
            _wallpapers.ApplyForActiveDesktop(desktopId, wallpaper);
        }

        _lastMessage = $"Realm wallpaper saved for {desktopId:B}.";
        _logger.Info(_lastMessage);
    }

    public void ClearRealmWallpaper(Guid desktopId)
    {
        EnsureInitialized();
        _ = FindVirtualDesktopOrThrow(desktopId);
        Config.RealmWallpapers.Remove(ToConfigGuidKey(desktopId));
        _wallpapers.ClearNativeAssignment(desktopId);
        _configService.Save(Config);
        _lastMessage = $"DeskRealm wallpaper assignment removed for {desktopId:B}. Windows keeps the currently visible wallpaper until you choose another one.";
        _logger.Info(_lastMessage);
    }

    /// <summary>
    /// True only for the Windows Known Folder explicitly captured as DeskRealm's original
    /// Desktop during first-run setup. Other absolute assignments remain external and strict.
    /// </summary>
    public bool IsNativeDesktopRealm(Guid desktopId)
    {
        EnsureInitialized();
        return IconLayoutManagementPolicy.IsNativeDesktopAssignment(
            desktopId,
            Config.Assignments,
            Config.OriginalDesktopPath);
    }

    public void UpdateRealmProfile(Guid desktopId, bool isFavorite, bool activateOnDeskRealmStartup, string? hotkey)
    {
        EnsureInitialized();
        if (!_virtualDesktop.GetVirtualDesktops().Any(desktop => desktop.Id == desktopId))
        {
            throw new InvalidOperationException($"Cannot update profile for missing Windows virtual desktop {desktopId:B}.");
        }

        var key = ToConfigGuidKey(desktopId);
        // Validate every user input before mutating the in-memory configuration. A failed
        // hotkey save must never silently clear the previous mapping or profile flags.
        var normalizedHotkey = string.IsNullOrWhiteSpace(hotkey) ? null : HotkeyParser.Parse(desktopId, hotkey.Trim()).Text;
        if (normalizedHotkey is not null)
        {
            var duplicate = Config.RealmHotkeys.FirstOrDefault(pair =>
                !string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(pair.Value, normalizedHotkey, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(duplicate.Key))
            {
                throw new InvalidOperationException($"Duplicate realm hotkey: {normalizedHotkey}. It is already assigned to {duplicate.Key}.");
            }
        }

        // Realm Studio v0.7.0 treats the star as the single default-realm contract.
        // The legacy ActivateOnDeskRealmStartup field is mirrored for migration/audit,
        // but runtime startup selects only the unique default realm.
        if (isFavorite || activateOnDeskRealmStartup)
        {
            foreach (var profile in Config.RealmProfiles.Values)
            {
                profile.IsFavorite = false;
                profile.ActivateOnDeskRealmStartup = false;
            }
        }

        var isDefault = isFavorite || activateOnDeskRealmStartup;
        Config.RealmProfiles[key] = new RealmProfile
        {
            IsFavorite = isDefault,
            ActivateOnDeskRealmStartup = isDefault
        };
        Config.RealmHotkeys.Remove(key);
        if (normalizedHotkey is not null)
        {
            Config.RealmHotkeys[key] = normalizedHotkey;
        }

        _configService.Save(Config);
        _lastMessage = $"Realm profile saved for {desktopId:B}.";
        _logger.Info(_lastMessage);
    }

    public void SetDefaultRealm(Guid desktopId)
    {
        EnsureInitialized();
        _ = FindVirtualDesktopOrThrow(desktopId);
        var profile = GetRealmProfile(desktopId);
        if (profile.IsFavorite)
        {
            _lastMessage = $"Realm already selected as default: {desktopId:B}.";
            _logger.Info(_lastMessage);
            return;
        }

        UpdateRealmProfile(desktopId, isFavorite: true, activateOnDeskRealmStartup: true, GetRealmHotkey(desktopId));
        _lastMessage = $"Default realm selected: {desktopId:B}.";
        _logger.Info(_lastMessage);
    }

    public void ToggleRealmLock(Guid desktopId)
    {
        EnsureInitialized();
        if (IsRealmLocked(desktopId))
        {
            UnlockRealmLayoutsForDesktop(desktopId);
            return;
        }

        LockRealmLayoutsForDesktop(desktopId);
    }

    public void UpdateRealmHotkey(Guid desktopId, string? hotkey)
    {
        EnsureInitialized();
        var profile = GetRealmProfile(desktopId);
        UpdateRealmProfile(desktopId, profile.IsFavorite, profile.ActivateOnDeskRealmStartup, hotkey);
    }

    public bool TryGetDefaultRealm(out Guid desktopId)
    {
        EnsureInitialized();
        var item = Config.RealmProfiles.FirstOrDefault(pair => pair.Value.IsFavorite && Guid.TryParse(pair.Key, out _));
        if (string.IsNullOrWhiteSpace(item.Key) || !Guid.TryParse(item.Key, out desktopId))
        {
            desktopId = Guid.Empty;
            return false;
        }
        return true;
    }

    public void SwitchToDefaultRealmIfConfigured()
    {
        EnsureInitialized();
        if (!Config.Enabled)
        {
            _logger.Info("Default realm startup switch skipped: DeskRealm automation is disabled.");
            return;
        }
        if (!TryGetDefaultRealm(out var desktopId)) return;
        var current = _virtualDesktop.GetCurrentVirtualDesktop();
        if (current.Id == desktopId)
        {
            _logger.Info($"DeskRealm default realm already active at startup: {desktopId:B}.");
            return;
        }

        _logger.Info($"Switching to configured default realm at startup: {desktopId:B}.");
        SwitchToDesktop(desktopId);
    }

    public VirtualDesktopInfo CreateVirtualDesktop()
    {
        EnsureInitialized();
        EnsureDeskRealmEnabledForOperation("create Windows virtual desktop");
        var before = _virtualDesktop.GetVirtualDesktops().ToList();
        _keyboard.WaitForNavigationModifiersReleased(Config.HotkeyModifierReleaseTimeoutMs);
        _keyboard.CreateVirtualDesktop();
        var created = _navigator.WaitForNewDesktop(before.Select(item => item.Id).ToHashSet(), Config.DesktopStepConfirmationTimeoutMs);
        var realmPath = ResolveRealmPath(created, createIfMissing: true);
        SwitchTo(created, realmPath, force: true);
        _lastMessage = $"Windows virtual desktop created: #{created.Number} {created.Name} {created.Id:B}.";
        _logger.Info(_lastMessage);
        return created;
    }

    public void DeleteVirtualDesktop(Guid desktopId)
    {
        EnsureInitialized();
        EnsureDeskRealmEnabledForOperation("delete Windows virtual desktop");

        var desktops = _virtualDesktop.GetVirtualDesktops().OrderBy(item => item.Number).ToList();
        RetireStaleRealmMetadata(desktops);
        desktops = _virtualDesktop.GetVirtualDesktops().OrderBy(item => item.Number).ToList();

        if (desktops.Count <= 1)
        {
            throw new InvalidOperationException("Windows refuses to close the last virtual desktop. Create another desktop first.");
        }

        var target = desktops.FirstOrDefault(item => item.Id == desktopId)
            ?? throw new InvalidOperationException($"Cannot delete missing Windows virtual desktop {desktopId:B}.");
        var profile = GetRealmProfile(desktopId);
        if (profile.IsFavorite)
        {
            throw new InvalidOperationException("The default realm cannot be deleted. Choose another default realm first.");
        }
        if (IsRealmLocked(desktopId))
        {
            throw new InvalidOperationException("This realm is locked. Unlock the realm before deleting its Windows virtual desktop.");
        }
        if (IsLayoutLocked(desktopId) || IsCurrentVariantLocked(desktopId))
        {
            throw new InvalidOperationException("This realm has a protected layout/variant. Unlock it before deleting the desktop so deletion remains explicit.");
        }

        var current = _virtualDesktop.GetCurrentVirtualDesktop();
        if (current.Id != target.Id)
        {
            SwitchToDesktop(target.Id);
        }

        var targetRealmPath = ResolveRealmPath(target, createIfMissing: true);
        var targetRealmName = Path.GetFileName(targetRealmPath);
        SaveCurrentIconLayoutBaseline(target, targetRealmName, "before-deleted-desktop-backup");
        Config.RealmWallpapers.TryGetValue(ToConfigGuidKey(target.Id), out var targetWallpaper);

        // Prepare and verify the Documents recovery copy before asking Windows to close
        // the desktop. If backup creation fails, the desktop remains untouched.
        var backupPath = CreateDeletedRealmBackup(
            target,
            targetRealmPath,
            targetWallpaper,
            _virtualDesktop.GetVirtualDesktops(),
            includeLiveAliasFolder: true);

        VirtualDesktopInfo remainingCurrent;
        try
        {
            _keyboard.WaitForNavigationModifiersReleased(Config.HotkeyModifierReleaseTimeoutMs);
            _keyboard.CloseCurrentVirtualDesktop();
            remainingCurrent = _navigator.WaitForDesktopRemoval(
                target.Id,
                Config.DesktopStepConfirmationTimeoutMs);
        }
        catch
        {
            if (_virtualDesktop.GetVirtualDesktops().Any(desktop => desktop.Id == target.Id))
            {
                DeletedRealmBackupService.DeletePreparedBackup(backupPath);
            }

            throw;
        }

        var remainingDesktops = _virtualDesktop.GetVirtualDesktops();
        CompleteDeletedRealmRetirement(
            target,
            targetRealmPath,
            backupPath,
            remainingDesktops,
            allowSingleLiveAlias: true);
        RemoveDeletedRealmMetadata(target, targetRealmPath);

        var remainingPath = ResolveRealmPath(remainingCurrent, createIfMissing: true);
        SwitchTo(remainingCurrent, remainingPath, force: true);

        _lastMessage = backupPath is null
            ? $"Windows virtual desktop deleted: #{target.Number} {target.Name}. No desktop files or saved layout needed backup."
            : $"Windows virtual desktop deleted: #{target.Number} {target.Name}. Recovery copy saved to: {backupPath}";
        _logger.Info(_lastMessage);
    }

    /// <summary>
    /// Returns the single source-of-truth rename availability used by Realm Studio before
    /// user confirmation and again by RenameRealm before any mutation. Live desktop
    /// collisions are never downgraded to an archived-profile decision.
    /// </summary>
    public RealmNameAvailability GetRealmNameAvailability(Guid desktopId, string displayName)
    {
        EnsureInitialized();
        var desktop = FindVirtualDesktopOrThrow(desktopId);
        var name = displayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("A realm name is required.");
        }

        var folderName = RealmFolderNameSanitizer.FromVirtualDesktopName(name, Config.RealmNameMaxLength);
        if (string.Equals(desktop.Name, name, StringComparison.Ordinal))
        {
            return RealmNameAvailability.Unchanged(desktopId, name, folderName);
        }

        var desktops = _virtualDesktop.GetVirtualDesktops();
        var activeConflict = desktops.FirstOrDefault(candidate =>
            candidate.Id != desktopId &&
            (string.Equals(candidate.Name.Trim(), name, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(RealmFolderNameSanitizer.FromVirtualDesktopName(candidate.Name, Config.RealmNameMaxLength), folderName, StringComparison.OrdinalIgnoreCase)));

        if (activeConflict is null)
        {
            var liveDesktopIds = desktops.Select(candidate => candidate.Id).ToHashSet();
            var assignmentConflict = Config.Assignments.FirstOrDefault(pair =>
                !string.Equals(pair.Key, desktopId.ToString("B"), StringComparison.OrdinalIgnoreCase) &&
                IsAssignmentOwnedByLiveDesktop(pair.Key, liveDesktopIds) &&
                !IsAbsoluteRealmAssignment(pair.Value) &&
                string.Equals(pair.Value, folderName, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(assignmentConflict.Key) && Guid.TryParse(assignmentConflict.Key, out var assignmentDesktopId))
            {
                activeConflict = desktops.FirstOrDefault(candidate => candidate.Id == assignmentDesktopId);
            }
        }

        if (activeConflict is not null)
        {
            return RealmNameAvailability.LiveConflict(desktopId, name, folderName, activeConflict);
        }

        Config.ArchivedRealmProfiles.TryGetValue(folderName, out var archived);
        return RealmNameAvailability.Available(desktopId, name, folderName, archived);
    }

    public void RenameRealm(Guid desktopId, string displayName, RealmDuplicateResolution duplicateResolution)
    {
        EnsureInitialized();
        var desktop = FindVirtualDesktopOrThrow(desktopId);
        var name = string.IsNullOrWhiteSpace(displayName)
            ? throw new InvalidOperationException("Realm name cannot be empty.")
            : displayName.Trim();
        var nameAvailability = GetRealmNameAvailability(desktopId, name);
        if (nameAvailability.HasActiveConflict && nameAvailability.ActiveConflict is not null)
        {
            var conflict = nameAvailability.ActiveConflict;
            throw new InvalidOperationException(
                $"The name '{name}' is already used by active desktop #{conflict.Number} '{conflict.Name}'. " +
                "DeskRealm will not merge two live desktops. Choose a distinct name first.");
        }

        var assignmentKey = desktopId.ToString("B");
        var currentPath = ResolveRealmPath(desktop, createIfMissing: true);
        var assignment = Config.Assignments[assignmentKey];

        // The original Windows Desktop is deliberately represented by its absolute Known Folder
        // path after the explicit first-run association. It is not an arbitrary external realm:
        // Realm Studio may rename the *virtual desktop label*, but it must never move, rename,
        // remap, or otherwise mutate the native Desktop folder itself.
        if (IsAbsoluteRealmAssignment(assignment))
        {
            if (!IsOriginalNativeDesktopAssignment(assignment))
            {
                throw new InvalidOperationException("This realm points to an external Desktop path and cannot be renamed from Realm Studio.");
            }

            if (!string.Equals(desktop.Name, name, StringComparison.Ordinal))
            {
                _virtualDesktop.SetDesktopName(desktopId, name);
                _lastMessage = $"Native Desktop realm label persisted: {desktop.Name} -> {name}. The original Windows Desktop folder assignment was preserved unchanged.";
                _logger.Info(_lastMessage + $" desktop={desktopId:B}, nativePath='{assignment}'.");
            }
            else
            {
                _lastMessage = $"Native Desktop realm display name unchanged: {name}. The original Windows Desktop folder assignment was preserved unchanged.";
                _logger.Info(_lastMessage + $" desktop={desktopId:B}, nativePath='{assignment}'.");
            }

            return;
        }

        var folderName = RealmFolderNameSanitizer.FromVirtualDesktopName(name, Config.RealmNameMaxLength);
        var currentFolder = assignment;
        var targetPath = Path.Combine(Config.RealmsRoot!, folderName);
        var pathsAlreadyMatch = PathsEqual(currentPath, targetPath);
        var archived = nameAvailability.ArchivedProfile;
        var targetExists = Directory.Exists(targetPath) && !pathsAlreadyMatch;
        if (targetExists && archived is null)
        {
            throw new InvalidOperationException(
                $"A non-archived realm folder already exists for '{name}': {targetPath}. Resolve it manually rather than allowing DeskRealm to overwrite unknown files.");
        }

        if (archived is not null)
        {
            if (duplicateResolution == RealmDuplicateResolution.Ask)
            {
                throw new InvalidOperationException(
                    $"An archived realm named '{name}' requires an explicit reuse decision. Choose 'Reuse archived layout' or 'Start fresh' before saving. Nothing changed.");
            }

            if (duplicateResolution == RealmDuplicateResolution.ReuseArchivedLayout)
            {
                if (!Guid.TryParse(archived.SourceDesktopId, out var sourceDesktopId))
                {
                    throw new InvalidOperationException($"Archived realm '{name}' has an invalid source desktop GUID.");
                }
                IconLayoutPersistenceService.CopyLayoutForDesktop(sourceDesktopId, desktopId, folderName, overwriteTarget: true);
                if (archived.Wallpaper is not null && File.Exists(archived.Wallpaper.ManagedPath))
                {
                    Config.RealmWallpapers[ToConfigGuidKey(desktopId)] = archived.Wallpaper;
                    _wallpapers.PersistNativeAssignment(desktopId, archived.Wallpaper);
                }
                _logger.Info($"Archived realm layout explicitly reused: name='{folderName}', source={sourceDesktopId:B}, target={desktopId:B}.");
            }
            else if (duplicateResolution == RealmDuplicateResolution.OverwriteArchivedLayout)
            {
                IconLayoutPersistenceService.DeleteLayoutForDesktop(desktopId);
                _logger.Info($"Archived realm layout explicitly overwritten with a fresh target layout: name='{folderName}', target={desktopId:B}.");
            }
        }

        if (!pathsAlreadyMatch)
        {
            TemporarilyRestoreDesktopIfActiveRealm(currentPath, folderName);
            if (targetExists)
            {
                if (Directory.Exists(currentPath))
                {
                    var currentEntries = Directory.EnumerateFileSystemEntries(currentPath).Take(1).ToList();
                    if (currentEntries.Count > 0)
                    {
                        var archiveFolder = Path.Combine(Config.RealmsRoot!, $"_DeskRealmPreserved_{currentFolder}_{DateTimeOffset.Now:yyyyMMddHHmmss}");
                        Directory.Move(currentPath, archiveFolder);
                        _logger.Warn($"Current realm folder preserved during archived-name reuse: {currentPath} -> {archiveFolder}");
                    }
                    else
                    {
                        Directory.Delete(currentPath);
                    }
                }
            }
            else if (Directory.Exists(currentPath))
            {
                Directory.Move(currentPath, targetPath);
            }
            else
            {
                Directory.CreateDirectory(targetPath);
            }

            MoveRealmLockPathKey(currentPath, targetPath);
            Config.Assignments[assignmentKey] = folderName;
        }

        _virtualDesktop.SetDesktopName(desktopId, name);
        _configService.Save(Config);
        var renamedDesktop = new VirtualDesktopInfo(desktopId, name, desktop.Number);
        if (_virtualDesktop.GetCurrentVirtualDesktop().Id == desktopId)
        {
            SwitchTo(renamedDesktop, targetPath, force: true);
        }
        _lastMessage = $"Realm label persisted: {desktop.Name} -> {name}. GUID-bound hotkey/default/wallpaper metadata was retained; realm-path lock keys were migrated.";
        _logger.Info(_lastMessage);
    }

    public void SyncRealmNamesNow()
    {
        if (_config is null)
        {
            Initialize();
        }

        SyncAllRealmFolderNames(createIfMissing: true, reswitchCurrentDesktop: true);
    }

    public IReadOnlyList<IconLayoutRealmSnapshot> GetIconLayoutLockSnapshot()
    {
        EnsureInitialized();

        var currentDesktopId = _virtualDesktop.GetCurrentVirtualDesktop().Id;
        var desktops = _virtualDesktop.GetVirtualDesktops().OrderBy(desktop => desktop.Number).ToList();
        var groups = new Dictionary<string, IconLayoutRealmBuilder>(StringComparer.OrdinalIgnoreCase);

        foreach (var desktop in desktops)
        {
            // The original Windows Desktop is intentionally absent from DeskRealm's layout manager.
            if (IsNativeDesktopRealm(desktop.Id))
            {
                continue;
            }

            var realmPath = ResolveRealmPath(desktop, createIfMissing: true);
            var realmKey = BuildRealmLockKey(realmPath);
            if (!groups.TryGetValue(realmKey, out var builder))
            {
                builder = new IconLayoutRealmBuilder(realmPath, desktop.Number);
                groups.Add(realmKey, builder);
            }

            var layoutLocked = IsLayoutLocked(desktop.Id);
            var realmLocked = IsRealmLocked(desktop.Id);
            var currentTopology = desktop.Id == currentDesktopId ? DisplayTopologyService.Capture().Key : string.Empty;
            var variants = BuildVariantSnapshots(desktop, realmLocked, layoutLocked, currentTopology);
            builder.Layouts.Add(new IconLayoutEntrySnapshot(
                desktop.Id,
                layoutLocked,
                realmLocked || layoutLocked,
                variants.Any(variant => variant.HasSavedLayout),
                variants));
        }

        return groups.Values
            .OrderBy(group => group.FirstDesktopNumber)
            .Select(group => new IconLayoutRealmSnapshot(
                group.RealmPath,
                group.Layouts.Any(layout => IsRealmLocked(layout.DesktopId)),
                group.Layouts))
            .ToList();
    }

    private IReadOnlyList<IconLayoutVariantSnapshot> BuildVariantSnapshots(
        VirtualDesktopInfo desktop,
        bool realmLocked,
        bool layoutLocked,
        string currentTopologyKey)
    {
        var fileVariants = IconLayoutPersistenceService.ReadLayoutVariantsForDesktop(desktop.Id);
        if (fileVariants.Count == 0)
        {
            return new IconLayoutVariantSnapshot[]
            {
                new IconLayoutVariantSnapshot(
                    "pending-baseline",
                    "No saved icon layout yet",
                    null,
                    0,
                    !string.IsNullOrWhiteSpace(currentTopologyKey),
                    false,
                    realmLocked || layoutLocked,
                    false,
                    realmLocked,
                    layoutLocked)
            };
        }

        return fileVariants
            .Select(variant =>
            {
                var variantLocked = IsVariantLocked(BuildVariantLockKey(desktop.Id, variant.DisplayTopologyKey));
                return new IconLayoutVariantSnapshot(
                    variant.DisplayTopologyKey,
                    variant.Summary,
                    variant.SavedAt,
                    variant.IconCount,
                    !string.IsNullOrWhiteSpace(currentTopologyKey) && string.Equals(variant.DisplayTopologyKey, currentTopologyKey, StringComparison.OrdinalIgnoreCase),

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
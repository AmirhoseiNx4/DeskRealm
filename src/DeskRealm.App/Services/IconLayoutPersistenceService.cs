using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DeskRealm.App.Services;

internal sealed class IconLayoutPersistenceService
{
    private readonly DesktopIconShellService _desktopIcons;
    private readonly KnownFolderService _knownFolder;
    private readonly FileLogger _logger;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public IconLayoutPersistenceService(
        DesktopIconShellService desktopIcons,
        KnownFolderService knownFolder,
        FileLogger logger)
    {
        _desktopIcons = desktopIcons;
        _knownFolder = knownFolder;
        _logger = logger;
        Directory.CreateDirectory(LayoutRoot);
    }

    public static string LayoutRoot => Path.Combine(AppPaths.AppDataRoot, "icon-layouts");

    public void Save(Guid virtualDesktopId, string realmName)
    {
        SaveInternal(virtualDesktopId, realmName, saveOnlyIfChanged: false, operation: "save");
    }

    public void SaveCurrentVariant(Guid virtualDesktopId, string realmName)
    {
        SaveInternal(virtualDesktopId, realmName, saveOnlyIfChanged: false, operation: "manual-current-variant-save");
    }

    public void SaveIfChanged(Guid virtualDesktopId, string realmName)
    {
        SaveInternal(virtualDesktopId, realmName, saveOnlyIfChanged: true, operation: "autosave");
    }

    // Native Task View changes the Windows GUID before DeskRealm changes the Known Folder.
    // Save only the exact, still-visible source realm, never a speculative target view.
    public void SaveSourceViewIfMatched(Guid virtualDesktopId, string realmName, string realmPath)
    {
        var expected = NormalizePath(realmPath);
        try
        {
            if (!string.Equals(NormalizePath(_knownFolder.GetDesktopPath()), expected, StringComparison.OrdinalIgnoreCase))
                return;
            var topology = DisplayTopologyService.Capture();
            var probe = _desktopIcons.ProbeCurrentView(expected, out var captured);
            if (!probe.HasExactRealmMembership || probe.ExpectedEntryCount == 0 ||
                !string.Equals(NormalizePath(_knownFolder.GetDesktopPath()), expected, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(DisplayTopologyService.Capture().Key, topology.Key, StringComparison.OrdinalIgnoreCase))
            {
                _logger.Info($"Task View source save skipped: source membership or topology not verified for {realmName}.");
                return;
            }
            SaveInternal(virtualDesktopId, realmName, saveOnlyIfChanged: true,
                operation: "native-task-view-source-save", confirmedPositions: captured);
        }
        catch (ShellViewTransitionException ex)
        {
            _logger.Info($"Task View source save skipped during Explorer transition: {ex.Message}");
        }
    }

    public void SaveLockedMergeNewIcons(Guid virtualDesktopId, string realmName)
    {
        SaveLockedMergeNewIconsInternal(virtualDesktopId, realmName);
    }

    public bool DeleteVariant(Guid virtualDesktopId, string displayTopologyKey)
    {
        if (string.IsNullOrWhiteSpace(displayTopologyKey) ||
            string.Equals(displayTopologyKey, "pending-baseline", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot delete an icon layout variant without a persisted display topology key.");
        }

        var path = GetLayoutPath(virtualDesktopId);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Icon layout file not found: {path}", path);
        }

        var raw = File.ReadAllText(path);
        var layout = JsonSerializer.Deserialize<DesktopIconLayout>(raw, _jsonOptions)
            ?? throw new InvalidOperationException($"Unreadable icon layout: empty deserialization ({path}).");

        ValidateLayoutOwner(layout, virtualDesktopId, path);

        if (layout.Variants.Count == 0 && layout.Icons.Count > 0)
        {
            layout.Variants.Add(new DesktopIconLayoutVariant
            {
                DisplayTopologyKey = string.IsNullOrWhiteSpace(layout.DisplayTopologyKey) ? "legacy:no-topology" : layout.DisplayTopologyKey,
                DisplayTopologyFamilyKey = string.IsNullOrWhiteSpace(layout.DisplayTopologyFamilyKey) ? "legacy:no-family" : layout.DisplayTopologyFamilyKey,
                DisplayTopology = layout.DisplayTopology,
                SavedAt = layout.SavedAt,
                Icons = layout.Icons
            });
        }

        var before = layout.Variants.Count;
        layout.Variants = layout.Variants
            .Where(v => !string.Equals(v.DisplayTopologyKey, displayTopologyKey, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(v => v.SavedAt)
            .ToList();

        if (layout.Variants.Count == before)
        {
            throw new InvalidOperationException($"Icon layout variant not found for topology key: {displayTopologyKey}");
        }

        if (layout.Variants.Count == 0)
        {
            File.Delete(path);
            _logger.Info($"Icon layout variant deleted and empty layout file removed: {virtualDesktopId:B} (topology={displayTopologyKey}, path={path})");
            return true;
        }

        var latest = layout.Variants.OrderByDescending(v => v.SavedAt).First();
        layout.Version = 4;
        layout.SavedAt = latest.SavedAt;
        layout.DisplayTopologyKey = latest.DisplayTopologyKey;
        layout.DisplayTopologyFamilyKey = latest.DisplayTopologyFamilyKey;
        layout.DisplayTopology = latest.DisplayTopology;
        layout.Icons = latest.Icons;

        File.WriteAllText(path, JsonSerializer.Serialize(layout, _jsonOptions));
        _logger.Info($"Icon layout variant deleted: {virtualDesktopId:B} (topology={displayTopologyKey}, remaining={layout.Variants.Count}, path={path})");
        return true;
    }

    public void RestoreWhenReady(
        Guid virtualDesktopId,
        string realmName,
        string realmPath,
        int readinessTimeoutMs,
        int verificationTimeoutMs)
    {
        if (readinessTimeoutMs < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(readinessTimeoutMs));
        }

        var layoutPath = GetLayoutPath(virtualDesktopId);
        if (!File.Exists(layoutPath))
        {
            _logger.Info($"Icon layout restore skipped immediately: no saved layout for {realmName} {virtualDesktopId:B}.");
            return;
        }

        var expectedPath = NormalizePath(realmPath);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        string? previousFingerprint = null;
        DesktopViewProbe? lastProbe = null;
        var stableSamples = 0;
        var probeIndex = 0;
        var transientViewChanges = 0;
        string? lastTransitionMessage = null;

        while (stopwatch.ElapsedMilliseconds <= readinessTimeoutMs)
        {
            try
            {
                var currentKnownFolder = NormalizePath(_knownFolder.GetDesktopPath());
                if (string.Equals(currentKnownFolder, expectedPath, StringComparison.OrdinalIgnoreCase))
                {
                    lastProbe = _desktopIcons.ProbeCurrentView(expectedPath);
                    if (lastProbe.HasExactRealmMembership)
                    {
                        stableSamples = string.Equals(
                            previousFingerprint,
                            lastProbe.Fingerprint,
                            StringComparison.Ordinal)
                            ? stableSamples + 1
                            : 1;

                        if (stableSamples >= 2)
                        {
                            var readinessElapsedMs = stopwatch.Elapsed.TotalMilliseconds;
                            Restore(
                                virtualDesktopId,
                                realmName,
                                verificationTimeoutMs,
                                transitionAware: true);
                            stopwatch.Stop();

                            _logger.Info(
                                $"[PERF] Shell view ready and layout restore completed: realm={realmName}, " +
                                $"readinessElapsed={readinessElapsedMs:0.0} ms, totalElapsed={stopwatch.Elapsed.TotalMilliseconds:0.0} ms, " +
                                $"visible={lastProbe.VisibleItemCount}, expectedEntries={lastProbe.ExpectedEntryCount}, " +
                                $"expectedNameMatches={lastProbe.ExpectedNameMatchCount}, pathBacked={lastProbe.PathBackedItemCount}, " +
                                $"pathMatches={lastProbe.PathMatchCount}, commonDesktopPaths={lastProbe.CommonDesktopPathCount}, " +
                                $"outsideRealmPaths={lastProbe.OutsideRealmPathCount}, " +
                                $"foreignPathBacked={lastProbe.ForeignPathBackedItemCount}, " +
                                $"transientViewChanges={transientViewChanges}.");
                            return;
                        }
                    }
                    else
                    {
                        stableSamples = 0;
                    }

                    previousFingerprint = lastProbe.Fingerprint;
                }
                else
                {
                    stableSamples = 0;
                    previousFingerprint = null;
                }
            }
            catch (ShellViewTransitionException ex)
            {
                transientViewChanges++;
                lastTransitionMessage = ex.Message;
                stableSamples = 0;
                previousFingerprint = null;

                if (transientViewChanges == 1 || transientViewChanges % 8 == 0)
                {
                    _logger.Info(
                        $"Shell view transition observed while preparing '{realmName}' " +
                        $"(sample={transientViewChanges}, elapsed={stopwatch.Elapsed.TotalMilliseconds:0.0} ms, " +
                        $"reason={ex.Message}). Retrying adaptively.");
                }
            }

            AdaptiveWait(probeIndex++);
        }

        stopwatch.Stop();
        throw new ShellViewReadinessTimeoutException(
            $"Desktop Shell view did not become ready for '{realmName}' within {readinessTimeoutMs} ms. " +
            $"KnownFolder='{_knownFolder.GetDesktopPath()}', expected='{expectedPath}', " +
            $"visible={lastProbe?.VisibleItemCount.ToString() ?? "unknown"}, " +
            $"expectedEntries={lastProbe?.ExpectedEntryCount.ToString() ?? "unknown"}, " +
            $"expectedNameMatches={lastProbe?.ExpectedNameMatchCount.ToString() ?? "unknown"}, " +
            $"pathBacked={lastProbe?.PathBackedItemCount.ToString() ?? "unknown"}, " +
            $"pathMatches={lastProbe?.PathMatchCount.ToString() ?? "unknown"}, " +
            $"commonDesktopPaths={lastProbe?.CommonDesktopPathCount.ToString() ?? "unknown"}, " +
            $"outsideRealmPaths={lastProbe?.OutsideRealmPathCount.ToString() ?? "unknown"}, " +
            $"foreignPathBacked={lastProbe?.ForeignPathBackedItemCount.ToString() ?? "unknown"}, " +
            $"transientViewChanges={transientViewChanges}, " +
            $"lastTransition='{lastTransitionMessage ?? "none"}'.");
    }

    private static string NormalizePath(string path)
    {
        return Path.GetFullPath(path.Trim())
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static void AdaptiveWait(int probe)
    {
        if (probe < 2)
        {
            Thread.Yield();
            return;
        }

        Thread.Sleep(Math.Min(96, 2 << Math.Min(5, probe - 2)));
    }

    public void Restore(
        Guid virtualDesktopId,
        string realmName,
        int verificationTimeoutMs,
        bool transitionAware = false)
    {
        var path = GetLayoutPath(virtualDesktopId);
        if (!File.Exists(path))
        {
            _logger.Info($"Icon layout restore skipped: no saved layout for {realmName} {virtualDesktopId:B}.");
            return;
        }

        var currentTopology = DisplayTopologyService.Capture();
        var raw = File.ReadAllText(path);
        var layout = JsonSerializer.Deserialize<DesktopIconLayout>(raw, _jsonOptions)
            ?? throw new InvalidOperationException($"Unreadable icon layout: empty deserialization ({path}).");

        ValidateLayoutOwner(layout, virtualDesktopId, path);

        var invalidVariantCount = layout.Variants.Count(v => !IsVariantWithinSourceBounds(v));
        if (invalidVariantCount > 0)
        {
            _logger.Warn(
                $"Icon layout restore ignored {invalidVariantCount} saved variant(s) with coordinates outside their captured virtual display bounds for {realmName} {virtualDesktopId:B}.");
        }

        var selected = SelectVariant(layout, currentTopology);
        if (string.Equals(selected.MatchKind, "no-compatible-layout", StringComparison.Ordinal))
        {
            _logger.Info(
                $"No saved layout matches any connected physical monitor for {realmName} {virtualDesktopId:B}. " +
                "DeskRealm is leaving Windows' native monitor/Primary icon placement untouched and saving it as a new topology baseline.");
            SaveInternal(
                virtualDesktopId,
                realmName,
                saveOnlyIfChanged: false,
                operation: "windows-native-layout-baseline-after-primary-change");
            return;
        }

        if (selected.Icons.Count == 0)
        {
            _logger.Warn($"Icon layout restore skipped: no valid saved positions remain for {realmName} {virtualDesktopId:B}.");
            return;
        }

        var iconsToRestore = AdaptIconsToCurrentTopology(
            selected.Icons,
            selected.SourceTopology,
            currentTopology,
            out var unavailableIcons);

        if (iconsToRestore.Count == 0)
        {
            _logger.Info(
                $"No saved icons belong to a currently connected monitor for {realmName} {virtualDesktopId:B}. " +
                "DeskRealm is leaving all current positions under Windows Explorer's control.");
            if (!string.Equals(
                    selected.SourceTopology?.Key,
                    currentTopology.Key,
                    StringComparison.OrdinalIgnoreCase))
            {
                SaveInternal(
                    virtualDesktopId,
                    realmName,
                    saveOnlyIfChanged: false,
                    operation: "windows-native-layout-baseline-after-monitor-change");
            }

            return;
        }

        if (unavailableIcons.Count > 0)
        {
            var names = string.Join(", ", unavailableIcons.Take(8).Select(icon =>
                string.IsNullOrWhiteSpace(icon.DisplayName) ? icon.ItemKey : icon.DisplayName));
            _logger.Warn(
                $"Icon layout restore left {unavailableIcons.Count} icon(s) under Windows control because their saved physical monitor is not connected or could not be identified: {names}.");
        }

        var restored = _desktopIcons.RestorePositions(
            iconsToRestore,
            verificationTimeoutMs,
            transitionAware);

        // Save the resulting per-monitor positions as a variant for the current topology.
        // This records Windows' native placement after a Primary/topology change without
        // rewriting the older layout for a different monitor arrangement.
        if (unavailableIcons.Count > 0 ||
            !string.Equals(
                selected.SourceTopology?.Key,
                currentTopology.Key,
                StringComparison.OrdinalIgnoreCase))
        {
            SaveInternal(
                virtualDesktopId,
                realmName,
                saveOnlyIfChanged: false,
                operation: "per-monitor-adapted-topology-baseline");
        }

        _logger.Info(
            $"Icon layout restored: {realmName} {virtualDesktopId:B} -> {restored}/{iconsToRestore.Count} icons " +
            $"(variant={selected.MatchKind}, matchedMonitors={MonitorLayoutMapper.CountMatchingMonitors(selected.SourceTopology, currentTopology)}/{currentTopology.Screens.Count}, " +
            $"topology={currentTopology.Key}, path={path})");
    }


    public static void CopyLayoutForDesktop(Guid sourceDesktopId, Guid targetDesktopId, string targetRealmName, bool overwriteTarget)
    {
        if (sourceDesktopId == Guid.Empty || targetDesktopId == Guid.Empty) throw new InvalidOperationException("Layout reuse requires both source and target Windows desktop GUIDs.");
        var sourcePath = GetLayoutPathForDesktop(sourceDesktopId);
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("The archived realm does not have a saved icon layout to reuse.", sourcePath);
        var targetPath = GetLayoutPathForDesktop(targetDesktopId);
        if (File.Exists(targetPath) && !overwriteTarget)
        {
            throw new InvalidOperationException("The target realm already has a saved icon layout. Choose overwrite explicitly before reusing the archived layout.");
        }

        var options = new JsonSerializerOptions { WriteIndented = true, PropertyNameCaseInsensitive = true };
        var layout = JsonSerializer.Deserialize<DesktopIconLayout>(File.ReadAllText(sourcePath), options)
            ?? throw new InvalidOperationException($"Unreadable archived icon layout: {sourcePath}");
        ValidateLayoutOwner(layout, sourceDesktopId, sourcePath);
        layout.VirtualDesktopId = targetDesktopId.ToString("B");
        layout.RealmName = targetRealmName;
        layout.SavedAt = DateTimeOffset.Now;
        Directory.CreateDirectory(LayoutRoot);
        File.WriteAllText(targetPath, JsonSerializer.Serialize(layout, options));
    }

    public static void DeleteLayoutForDesktop(Guid desktopId)
    {
        var path = GetLayoutPathForDesktop(desktopId);
        if (File.Exists(path)) File.Delete(path);
    }

    public string GetLayoutPath(Guid virtualDesktopId)
    {
        return GetLayoutPathForDesktop(virtualDesktopId);
    }

    public static string GetLayoutPathForDesktop(Guid virtualDesktopId)
    {
        var safeGuid = virtualDesktopId.ToString("N");
        return Path.Combine(LayoutRoot, safeGuid + ".json");
    }


    public static IReadOnlyList<IconLayoutVariantFileSnapshot> ReadLayoutVariantsForDesktop(Guid virtualDesktopId)
    {
        var path = GetLayoutPathForDesktop(virtualDesktopId);
        if (!File.Exists(path))
        {
            return [];
        }

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        var raw = File.ReadAllText(path);
        var layout = JsonSerializer.Deserialize<DesktopIconLayout>(raw, options)
            ?? throw new InvalidOperationException($"Unreadable icon layout: empty deserialization ({path}).");

        ValidateLayoutOwner(layout, virtualDesktopId, path);

        if (layout.Variants.Count == 0 && layout.Icons.Count > 0)
        {
            layout.Variants.Add(new DesktopIconLayoutVariant
            {
                DisplayTopologyKey = string.IsNullOrWhiteSpace(layout.DisplayTopologyKey) ? "legacy:no-topology" : layout.DisplayTopologyKey,
                DisplayTopologyFamilyKey = string.IsNullOrWhiteSpace(layout.DisplayTopologyFamilyKey) ? "legacy:no-family" : layout.DisplayTopologyFamilyKey,
                DisplayTopology = layout.DisplayTopology,
                SavedAt = layout.SavedAt,
                Icons = layout.Icons
            });
        }

        return layout.Variants
            .Where(v => !string.IsNullOrWhiteSpace(v.DisplayTopologyKey))
            .OrderByDescending(v => v.SavedAt)
            .Select((variant, index) => new IconLayoutVariantFileSnapshot(
                variant.DisplayTopologyKey,
                variant.SavedAt,
                variant.Icons.Count,
                BuildVariantSummary(variant, index + 1)))
            .ToList();
    }


    private static string BuildVariantSummary(DesktopIconLayoutVariant variant, int index)
    {
        if (variant.DisplayTopology is null)
        {
            return $"Variant {index} · {ShortTopologyKey(variant.DisplayTopologyKey)}";
        }

        var topology = variant.DisplayTopology;
        var scaleSummary = string.Join("/", topology.Screens
            .Select(s => s.ScalePercent)
            .Distinct()
            .OrderBy(s => s)
            .Select(s => s + "%"));
        if (string.IsNullOrWhiteSpace(scaleSummary))
        {
            scaleSummary = "scale unknown";
        }

        return $"Variant {index} · {topology.Screens.Count} screen(s) · {topology.VirtualBoundsWidth}x{topology.VirtualBoundsHeight} · {scaleSummary}";
    }

    private static string ShortTopologyKey(string topologyKey)
    {
        if (string.IsNullOrWhiteSpace(topologyKey))
        {
            return "unknown topology";
        }

        return topologyKey.Length <= 18 ? topologyKey : topologyKey[..18] + "…";
    }

    private void SaveInternal(Guid virtualDesktopId, string realmName, bool saveOnlyIfChanged, string operation, IReadOnlyList<DesktopIconPosition>? confirmedPositions = null)
    {
        Directory.CreateDirectory(LayoutRoot);

        var topology = DisplayTopologyService.Capture();
        var capturedPositions = confirmedPositions ?? _desktopIcons.CapturePositions();
        if (!ArePositionsWithinTopologyBounds(capturedPositions, topology, out var outsideBounds))
        {
            var names = string.Join(", ", outsideBounds.Take(8).Select(icon =>
                string.IsNullOrWhiteSpace(icon.DisplayName) ? icon.ItemKey : icon.DisplayName));
            _logger.Warn(
                $"Icon layout save skipped: {outsideBounds.Count} captured position(s) fall outside the current virtual display bounds for {realmName} {virtualDesktopId:B}. " +
                $"Affected icons: {names}. Existing saved layout was preserved.");
            return;
        }

        var icons = EnrichIconsWithDisplayTopology(capturedPositions, topology, out var unmappedIcons);
        if (unmappedIcons.Count > 0)
        {
            var names = string.Join(", ", unmappedIcons.Take(8).Select(icon =>
                string.IsNullOrWhiteSpace(icon.DisplayName) ? icon.ItemKey : icon.DisplayName));
            _logger.Warn(
                $"Icon layout save skipped: {unmappedIcons.Count} icon(s) could not be assigned to an actual connected monitor. " +
                $"Existing saved layout was preserved. Affected icons: {names}.");
            return;
        }

        var path = GetLayoutPath(virtualDesktopId);
        var now = DateTimeOffset.Now;

        var layout = LoadExistingLayout(path, virtualDesktopId, realmName);
        ValidateLayoutOwner(layout, virtualDesktopId, path);

        var existingVariant = layout.Variants.FirstOrDefault(v =>
            string.Equals(v.DisplayTopologyKey, topology.Key, StringComparison.OrdinalIgnoreCase));

        if (saveOnlyIfChanged && existingVariant is not null &&
            LayoutFingerprint(existingVariant.Icons) == LayoutFingerprint(icons))
        {
            _logger.Info($"Icon layout autosave skipped: no layout change detected for {realmName} {virtualDesktopId:B} under topology {topology.Key}.");
            return;
        }

        var replacement = new DesktopIconLayoutVariant
        {
            DisplayTopologyKey = topology.Key,
            DisplayTopologyFamilyKey = topology.FamilyKey,
            DisplayTopology = topology,
            SavedAt = now,
            Icons = icons
        };

        var preservedVariants = ReplaceExactVariantPreservingOthers(
            layout,
            replacement,
            operation,
            maximumVariantCount: 24);

        layout.Version = 4;
        layout.VirtualDesktopId = virtualDesktopId.ToString("B");
        layout.RealmName = realmName;
        layout.SavedAt = now;
        layout.DisplayTopologyKey = topology.Key;
        layout.DisplayTopologyFamilyKey = topology.FamilyKey;
        layout.DisplayTopology = topology;
        layout.Icons = icons;

        var raw = JsonSerializer.Serialize(layout, _jsonOptions);
        AssertSerializedPreservedVariantsUnchanged(
            raw,
            preservedVariants,
            topology.Key,
            operation,
            virtualDesktopId,
            path);
        File.WriteAllText(path, raw);

        var mode = saveOnlyIfChanged ? "autosaved" : "saved";
        _logger.Info(
            $"Icon layout {mode}: {realmName} {virtualDesktopId:B} -> {icons.Count} icons " +
            $"(operation={operation}, monitors={topology.Screens.Count}, currentTopology={topology.Key}, preservedVariants={preservedVariants.Count}, " +
            $"variants={layout.Variants.Count}, path={path})");
    }

    private void SaveLockedMergeNewIconsInternal(Guid virtualDesktopId, string realmName)
    {
        Directory.CreateDirectory(LayoutRoot);

        var topology = DisplayTopologyService.Capture();
        var capturedPositions = _desktopIcons.CapturePositions();
        if (!ArePositionsWithinTopologyBounds(capturedPositions, topology, out var outsideBounds))
        {
            var names = string.Join(", ", outsideBounds.Take(8).Select(icon =>
                string.IsNullOrWhiteSpace(icon.DisplayName) ? icon.ItemKey : icon.DisplayName));
            _logger.Warn(
                $"Locked icon-layout merge skipped: {outsideBounds.Count} captured position(s) fall outside the current virtual display bounds for {realmName} {virtualDesktopId:B}. " +
                $"Affected icons: {names}. Existing saved layout was preserved.");
            return;
        }

        var capturedIcons = EnrichIconsWithDisplayTopology(capturedPositions, topology, out var unmappedIcons);
        if (unmappedIcons.Count > 0)
        {
            _logger.Warn(
                $"Locked icon-layout merge skipped: {unmappedIcons.Count} icon(s) could not be assigned to a connected monitor. " +
                "Existing saved layout was preserved.");
            return;
        }

        var path = GetLayoutPath(virtualDesktopId);
        var now = DateTimeOffset.Now;

        var layout = LoadExistingLayout(path, virtualDesktopId, realmName);
        ValidateLayoutOwner(layout, virtualDesktopId, path);

        var existingVariant = layout.Variants.FirstOrDefault(v =>
            string.Equals(v.DisplayTopologyKey, topology.Key, StringComparison.OrdinalIgnoreCase));

        if (existingVariant is null || existingVariant.Icons.Count == 0)
        {
            SaveInternal(virtualDesktopId, realmName, saveOnlyIfChanged: false, operation: "locked-baseline-save");
            _logger.Info($"Icon layout locked baseline saved: {realmName} {virtualDesktopId:B} -> {capturedIcons.Count} icons (topology={topology.Key}, path={path})");
            return;
        }

        var existingIconsOnConnectedMonitors = AdaptIconsToCurrentTopology(
            existingVariant.Icons,
            existingVariant.DisplayTopology,
            topology,
            out var unavailableExistingIcons);
        if (unavailableExistingIcons.Count > 0)
        {
            _logger.Warn(
                $"Locked icon-layout merge skipped: {unavailableExistingIcons.Count} saved icon(s) no longer map safely to a connected physical monitor. " +
                "Existing saved layout was preserved.");
            return;
        }

        var existingIdentityKeys = BuildIconIdentitySet(existingIconsOnConnectedMonitors);
        var newIcons = capturedIcons
            .Where(icon => !IconMatchesExisting(icon, existingIdentityKeys))
            .ToList();
        var monitorNormalizationChanged =
            LayoutFingerprint(existingVariant.Icons) != LayoutFingerprint(existingIconsOnConnectedMonitors);

        if (newIcons.Count == 0 && !monitorNormalizationChanged)
        {
            _logger.Info($"Icon layout locked autosave skipped: no new icons or per-monitor normalization needed for {realmName} {virtualDesktopId:B} under topology {topology.Key}.");
            return;
        }

        // Preserve the saved collection order. Coordinates and monitor identity define
        // the user's layout; never sort or move icons to the Windows Primary monitor.
        var mergedIcons = existingIconsOnConnectedMonitors
            .Concat(newIcons)
            .ToList();

        var replacement = new DesktopIconLayoutVariant
        {
            DisplayTopologyKey = topology.Key,
            DisplayTopologyFamilyKey = topology.FamilyKey,
            DisplayTopology = topology,
            SavedAt = now,
            Icons = mergedIcons
        };

        var preservedVariants = ReplaceExactVariantPreservingOthers(
            layout,
            replacement,
            operation: "locked-merge-new-icons",
            maximumVariantCount: 24);

        layout.Version = 4;
        layout.VirtualDesktopId = virtualDesktopId.ToString("B");
        layout.RealmName = realmName;
        layout.SavedAt = now;
        layout.DisplayTopologyKey = topology.Key;
        layout.DisplayTopologyFamilyKey = topology.FamilyKey;
        layout.DisplayTopology = topology;
        layout.Icons = mergedIcons;

        var raw = JsonSerializer.Serialize(layout, _jsonOptions);
        AssertSerializedPreservedVariantsUnchanged(
            serializedLayout: raw,
            expected: preservedVariants,
            excludedTopologyKey: topology.Key,
            operation: "locked-merge-new-icons",
            virtualDesktopId: virtualDesktopId,
            path: path);
        File.WriteAllText(path, raw);

        _logger.Info(
            $"Icon layout locked autosave merged new icons: {realmName} {virtualDesktopId:B} -> " +
            $"new={newIcons.Count}, total={mergedIcons.Count}, monitors={topology.Screens.Count}, topology={topology.Key}, " +
            $"preservedVariants={preservedVariants.Count}, variants={layout.Variants.Count}, path={path}");
    }

    private IReadOnlyList<PreservedVariantFingerprint> ReplaceExactVariantPreservingOthers(
        DesktopIconLayout layout,
        DesktopIconLayoutVariant replacement,
        string operation,
        int maximumVariantCount)
    {
        if (string.IsNullOrWhiteSpace(replacement.DisplayTopologyKey))
        {
            throw new InvalidOperationException($"Cannot {operation}: current display topology key is empty.");
        }

        var matchingIndexes = layout.Variants
            .Select((variant, index) => new { variant, index })
            .Where(entry => string.Equals(
                entry.variant.DisplayTopologyKey,
                replacement.DisplayTopologyKey,
                StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.index)
            .ToList();

        if (matchingIndexes.Count > 1)
        {
            throw new InvalidOperationException(
                $"Cannot {operation}: layout contains {matchingIndexes.Count} variants with the same topology key " +
                $"'{replacement.DisplayTopologyKey}'. Resolve duplicate layout metadata before saving.");
        }

        var preservedBefore = CapturePreservedVariantFingerprints(layout.Variants, replacement.DisplayTopologyKey);
        var updatedVariants = layout.Variants.ToList();

        if (matchingIndexes.Count == 1)
        {
            updatedVariants[matchingIndexes[0]] = replacement;
        }
        else
        {
            if (updatedVariants.Count >= maximumVariantCount)
            {
                throw new InvalidOperationException(
                    $"Cannot {operation}: this layout already contains the maximum of {maximumVariantCount} display-topology variants. " +
                    "Delete an obsolete variant explicitly before saving a new topology. No existing variant was removed.");
            }

            updatedVariants.Insert(0, replacement);
        }

        AssertPreservedVariantsUnchanged(
            preservedBefore,
            updatedVariants,
            replacement.DisplayTopologyKey,
            operation);

        layout.Variants = updatedVariants;
        return preservedBefore;
    }

    private void AssertSerializedPreservedVariantsUnchanged(
        string serializedLayout,
        IReadOnlyList<PreservedVariantFingerprint> expected,
        string excludedTopologyKey,
        string operation,
        Guid virtualDesktopId,
        string path)
    {
        var roundTrip = JsonSerializer.Deserialize<DesktopIconLayout>(serializedLayout, _jsonOptions)
            ?? throw new InvalidOperationException(
                $"Refusing {operation}: serialized layout validation returned an empty document. No layout file was written.");

        ValidateLayoutOwner(roundTrip, virtualDesktopId, path);
        AssertPreservedVariantsUnchanged(expected, roundTrip.Variants, excludedTopologyKey, operation);
    }

    private List<PreservedVariantFingerprint> CapturePreservedVariantFingerprints(
        IEnumerable<DesktopIconLayoutVariant> variants,
        string excludedTopologyKey)
    {
        return variants
            .Where(variant => !string.Equals(
                variant.DisplayTopologyKey,
                excludedTopologyKey,
                StringComparison.OrdinalIgnoreCase))
            .Select(variant => new PreservedVariantFingerprint(
                variant.DisplayTopologyKey,
                FingerprintVariant(variant)))
            .ToList();
    }

    private void AssertPreservedVariantsUnchanged(
        IReadOnlyList<PreservedVariantFingerprint> expected,
        IEnumerable<DesktopIconLayoutVariant> variants,
        string excludedTopologyKey,
        string operation)
    {
        var actual = CapturePreservedVariantFingerprints(variants, excludedTopologyKey);
        if (actual.Count != expected.Count)
        {
            throw new InvalidOperationException(
                $"Refusing {operation}: non-current variant count changed from {expected.Count} to {actual.Count}. " +
                "No layout file was written.");
        }

        for (var index = 0; index < expected.Count; index++)
        {
            var before = expected[index];
            var after = actual[index];
            if (!string.Equals(before.TopologyKey, after.TopologyKey, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(before.ContentFingerprint, after.ContentFingerprint, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Refusing {operation}: preserved variant integrity changed at index {index} " +
                    $"('{before.TopologyKey}' -> '{after.TopologyKey}'). No layout file was written.");
            }
        }
    }

    private string FingerprintVariant(DesktopIconLayoutVariant variant)
    {
        var json = JsonSerializer.Serialize(variant, _jsonOptions);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    private DesktopIconLayout LoadExistingLayout(string path, Guid virtualDesktopId, string realmName)
    {
        if (!File.Exists(path))
        {
            return new DesktopIconLayout
            {
                Version = 4,
                VirtualDesktopId = virtualDesktopId.ToString("B"),
                RealmName = realmName
            };
        }

        var raw = File.ReadAllText(path);
        var layout = JsonSerializer.Deserialize<DesktopIconLayout>(raw, _jsonOptions)
            ?? throw new InvalidOperationException($"Unreadable icon layout: empty deserialization ({path}).");

        if (layout.Variants.Count == 0 && layout.Icons.Count > 0)
        {
            layout.Variants.Add(new DesktopIconLayoutVariant
            {
                DisplayTopologyKey = string.IsNullOrWhiteSpace(layout.DisplayTopologyKey) ? "legacy:no-topology" : layout.DisplayTopologyKey,
                DisplayTopologyFamilyKey = string.IsNullOrWhiteSpace(layout.DisplayTopologyFamilyKey) ? "legacy:no-family" : layout.DisplayTopologyFamilyKey,
                DisplayTopology = layout.DisplayTopology,
                SavedAt = layout.SavedAt,
                Icons = layout.Icons
            });
        }

        return layout;
    }

    private static void ValidateLayoutOwner(DesktopIconLayout layout, Guid virtualDesktopId, string path)
    {
        if (!string.Equals(layout.VirtualDesktopId, virtualDesktopId.ToString("B"), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Invalid icon layout: file {path} declares {layout.VirtualDesktopId}, expected {virtualDesktopId:B}.");
        }
    }

    private static SelectedIconVariant SelectVariant(DesktopIconLayout layout, DisplayTopologySnapshot currentTopology)
    {
        // Never restore a snapshot containing coordinates outside the virtual bounds it recorded.
        var validVariants = layout.Variants
            .Where(IsVariantWithinSourceBounds)
            .ToList();

        var exact = validVariants
            .Where(v => string.Equals(v.DisplayTopologyKey, currentTopology.Key, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(v => v.SavedAt)
            .FirstOrDefault();
        if (exact is not null)
        {
            return new SelectedIconVariant("exact-topology", exact.Icons, exact.DisplayTopology);
        }

        // Older layouts may not contain physical monitor identity. Geometry is accepted
        // only when the physical monitor can still be identified without relying on GDI labels.
        var exactGeometry = validVariants
            .Where(v => HasSameExactTopologyGeometry(v.DisplayTopology, currentTopology))
            .OrderByDescending(v => v.SavedAt)
            .FirstOrDefault();
        if (exactGeometry is not null)
        {
            return new SelectedIconVariant("exact-topology-device-renumbered", exactGeometry.Icons, exactGeometry.DisplayTopology);
        }

        // Restore by physical monitor identity, not by the current Primary role.
        // Windows may legitimately change which screen is Primary when displays are
        // connected or disconnected; icons saved on every still-connected monitor must
        // return to that same physical monitor without being redirected to Primary.
        var compatibleMonitorVariant = validVariants
            .Select(variant => new
            {
                Variant = variant,
                MatchedMonitors = MonitorLayoutMapper.CountMatchingMonitors(variant.DisplayTopology, currentTopology),
                SourceMonitorCount = variant.DisplayTopology?.Screens.Count ?? 0
            })
            .Where(candidate => candidate.MatchedMonitors > 0)
            .OrderByDescending(candidate => candidate.MatchedMonitors)
            .ThenByDescending(candidate => candidate.SourceMonitorCount == 0
                ? 0
                : candidate.MatchedMonitors / (double)candidate.SourceMonitorCount)
            .ThenByDescending(candidate => candidate.Variant.SavedAt)
            .FirstOrDefault();

        if (compatibleMonitorVariant is not null)
        {
            return new SelectedIconVariant(
                "matching-physical-monitors",
                compatibleMonitorVariant.Variant.Icons,
                compatibleMonitorVariant.Variant.DisplayTopology);
        }

        // A very old single-screen snapshot with no topology metadata can be used only
        // when there is exactly one possible target display.
        if (layout.Icons.Count > 0 &&
            layout.DisplayTopology is null &&
            currentTopology.Screens.Count == 1 &&
            ArePositionsWithinTopologyBounds(layout.Icons, layout.DisplayTopology, out _))
        {
            return new SelectedIconVariant("legacy-single-screen", layout.Icons, null);
        }

        if (validVariants.Count == 0 &&
            !ArePositionsWithinTopologyBounds(layout.Icons, layout.DisplayTopology, out _))
        {
            return new SelectedIconVariant("no-valid-layout", [], layout.DisplayTopology);
        }

        return new SelectedIconVariant("no-compatible-layout", [], currentTopology);
    }

    private static bool IsVariantWithinSourceBounds(DesktopIconLayoutVariant variant)
        => ArePositionsWithinTopologyBounds(variant.Icons, variant.DisplayTopology, out _);

    private static bool ArePositionsWithinTopologyBounds(
        IReadOnlyCollection<DesktopIconPosition> icons,
        DisplayTopologySnapshot? topology,
        out List<DesktopIconPosition> outsideBounds)
    {
        outsideBounds = [];
        if (topology is null || topology.VirtualBoundsWidth <= 0 || topology.VirtualBoundsHeight <= 0)
        {
            return true;
        }

        var minX = (long)topology.VirtualBoundsX;
        var minY = (long)topology.VirtualBoundsY;
        var maxX = minX + topology.VirtualBoundsWidth;
        var maxY = minY + topology.VirtualBoundsHeight;
        outsideBounds = icons
            .Where(icon => icon.X < minX || icon.X >= maxX || icon.Y < minY || icon.Y >= maxY)
            .ToList();
        return outsideBounds.Count == 0;
    }

    private static bool HasSameExactTopologyGeometry(
        DisplayTopologySnapshot? source,
        DisplayTopologySnapshot current)
    {
        if (source is null ||
            source.VirtualBoundsX != current.VirtualBoundsX ||
            source.VirtualBoundsY != current.VirtualBoundsY ||
            source.VirtualBoundsWidth != current.VirtualBoundsWidth ||
            source.VirtualBoundsHeight != current.VirtualBoundsHeight ||
            source.Screens.Count != current.Screens.Count)
        {
            return false;
        }

        var sourceScreens = OrderScreensByPosition(source.Screens);
        var currentScreens = OrderScreensByPosition(current.Screens);
        for (var index = 0; index < sourceScreens.Count; index++)
        {
            if (!SameScreenGeometry(sourceScreens[index], currentScreens[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static List<DisplayScreenInfo> OrderScreensByPosition(IEnumerable<DisplayScreenInfo> screens)
        => screens
            .OrderBy(screen => screen.BoundsX)
            .ThenBy(screen => screen.BoundsY)
            .ThenBy(screen => screen.BoundsWidth)
            .ThenBy(screen => screen.BoundsHeight)
            .ToList();

    private static bool SameScreenGeometry(DisplayScreenInfo left, DisplayScreenInfo right)
        => MonitorLayoutMapper.AreSamePhysicalMonitor(left, right) &&
           left.BoundsX == right.BoundsX &&
           left.BoundsY == right.BoundsY &&
           left.BoundsWidth == right.BoundsWidth &&
           left.BoundsHeight == right.BoundsHeight &&
           left.WorkingX == right.WorkingX &&
           left.WorkingY == right.WorkingY &&
           left.WorkingWidth == right.WorkingWidth &&
           left.WorkingHeight == right.WorkingHeight &&
           left.EffectiveDpiX == right.EffectiveDpiX &&
           left.EffectiveDpiY == right.EffectiveDpiY &&
           left.ScalePercent == right.ScalePercent &&
           string.Equals(left.Orientation, right.Orientation, StringComparison.OrdinalIgnoreCase);

    private static List<DesktopIconPosition> EnrichIconsWithDisplayTopology(
        IEnumerable<DesktopIconPosition> icons,
        DisplayTopologySnapshot topology,
        out List<DesktopIconPosition> unmapped)
        => MonitorLayoutMapper.EnrichWithMonitorInfo(icons, topology, out unmapped);

    private static List<DesktopIconPosition> AdaptIconsToCurrentTopology(
        IReadOnlyList<DesktopIconPosition> icons,
        DisplayTopologySnapshot? sourceTopology,
        DisplayTopologySnapshot currentTopology,
        out List<DesktopIconPosition> unavailable)
        => MonitorLayoutMapper.MapToConnectedMonitors(icons, sourceTopology, currentTopology, out unavailable);

    private static HashSet<string> BuildIconIdentitySet(IEnumerable<DesktopIconPosition> icons)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in icons)
        {
            foreach (var key in EnumerateIconIdentityKeys(icon))
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    private static bool IconMatchesExisting(DesktopIconPosition icon, HashSet<string> existingIdentityKeys)
    {
        return EnumerateIconIdentityKeys(icon).Any(existingIdentityKeys.Contains);
    }

    private static IEnumerable<string> EnumerateIconIdentityKeys(DesktopIconPosition icon)
    {
        if (!string.IsNullOrWhiteSpace(icon.ItemKey))
        {
            yield return "item:" + icon.ItemKey.Trim();
        }

        if (!string.IsNullOrWhiteSpace(icon.ShellParsingName))
        {
            yield return "parsing:" + icon.ShellParsingName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(icon.ShellDisplayName))
        {
            yield return "shell-display:" + icon.ShellDisplayName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(icon.DisplayName))
        {
            yield return "display:" + icon.DisplayName.Trim();
        }

        foreach (var identity in icon.IdentityKeys.Where(k => !string.IsNullOrWhiteSpace(k)))
        {
            yield return "identity:" + identity.Trim();
        }
    }

    private static string LayoutFingerprint(IEnumerable<DesktopIconPosition> icons)
    {
        var builder = new StringBuilder();
        foreach (var icon in icons
                     .Where(i => !string.IsNullOrWhiteSpace(i.ItemKey))
                     .OrderBy(i => i.ItemKey, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append(icon.ItemKey).Append('|').Append(icon.X).Append('|').Append(icon.Y).Append('\n');
        }

        var bytes = Encoding.UTF8.GetBytes(builder.ToString());
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private sealed record PreservedVariantFingerprint(string TopologyKey, string ContentFingerprint);

    private readonly record struct SelectedIconVariant(string MatchKind, List<DesktopIconPosition> Icons, DisplayTopologySnapshot? SourceTopology);
}

internal sealed record IconLayoutVariantFileSnapshot(
    string DisplayTopologyKey,
    DateTimeOffset SavedAt,
    int IconCount,
    string Summary);


/// <summary>
/// A bounded automatic restore waited for Explorer to expose a stable, exact target-realm view
/// but reached its configured upper bound. This is a visible transient readiness result, not
/// evidence that the worker, layout file or Desktop mapping is corrupt.
/// </summary>
internal sealed class ShellViewReadinessTimeoutException : TimeoutException
{
    public ShellViewReadinessTimeoutException(string message) : base(message)
    {
    }
}

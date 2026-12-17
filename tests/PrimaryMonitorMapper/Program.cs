using DeskRealm.App.Services;

var nativeDesktopPath = @"C:\Users\Tester\Desktop";
var managedDesktopPath = @"C:\Users\Tester\AppData\Local\DeskRealm\Realms\Desktop 2";
Assert(IconLayoutManagementPolicy.IsNativeDesktopPath(nativeDesktopPath, nativeDesktopPath),
    "the original Windows Desktop is classified as native and unmanaged");
Assert(IconLayoutManagementPolicy.IsNativeDesktopPath(@"c:\users\tester\desktop\\", nativeDesktopPath),
    "native Desktop path matching is case-insensitive and trailing-separator safe");
Assert(!IconLayoutManagementPolicy.IsNativeDesktopPath(managedDesktopPath, nativeDesktopPath),
    "managed virtual-desktop folders remain eligible for DeskRealm layout management");
Assert(!IconLayoutManagementPolicy.IsNativeDesktopPath("Desktop 2", nativeDesktopPath),
    "relative realm names are not mistaken for the original Windows Desktop");
Assert(!IconLayoutManagementPolicy.IsNativeDesktopPath(null, nativeDesktopPath),
    "a missing realm path is never classified as the native Desktop");

var managedRoot = @"C:\Users\Tester\AppData\Local\DeskRealm\Realms";
Assert(IconLayoutManagementPolicy.IsManagedRealmPath(
        Path.Combine(managedRoot, "Desktop 2"), managedRoot, nativeDesktopPath),
    "a child folder under the managed realms root is eligible for management");
Assert(!IconLayoutManagementPolicy.IsManagedRealmPath(
        Path.Combine(managedRoot, "Native Desktop"), managedRoot, Path.Combine(managedRoot, "Native Desktop")),
    "the original Desktop remains unmanaged even if a custom realms root contains it");

// Desktop identity must not depend on ordinal position or a fixed desktop count.
// Exercise one through 64 desktops, with the native Desktop at the beginning,
// middle and end of the current Windows ordering.
foreach (var desktopCount in new[] { 1, 2, 3, 4, 5, 10, 32, 64 })
{
    var nativePositions = new[] { 0, desktopCount / 2, desktopCount - 1 }.Distinct();
    foreach (var nativePosition in nativePositions)
    {
        var desktopIds = Enumerable.Range(0, desktopCount)
            .Select(_ => Guid.NewGuid())
            .ToArray();
        var assignments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < desktopIds.Length; index++)
        {
            var assignment = index == nativePosition
                ? nativeDesktopPath
                : Path.Combine(managedRoot, $"Desktop {index + 1}");
            assignments.Add(desktopIds[index].ToString("B"), assignment);
        }

        var nativeIds = desktopIds
            .Where(id => IconLayoutManagementPolicy.IsNativeDesktopAssignment(id, assignments, nativeDesktopPath))
            .ToList();
        Assert(nativeIds.Count == 1 && nativeIds[0] == desktopIds[nativePosition],
            $"native Desktop is identified by GUID/path, not order (count={desktopCount}, position={nativePosition + 1})");

        var managedCount = desktopIds.Count(id =>
            !IconLayoutManagementPolicy.IsNativeDesktopAssignment(id, assignments, nativeDesktopPath));
        Assert(managedCount == desktopCount - 1,
            $"all other desktops remain independently manageable (count={desktopCount})");
    }
}

foreach (var value in new[] { "1", "5", "10", "32", "33", "64", "128", "1000" })
{
    Assert(VirtualDesktopNumberPolicy.IsValidLegacyDesktopNumber(value),
        $"legacy hotkey desktop number {value} is accepted without an artificial 32-desktop cap");
}
foreach (var value in new[] { "0", "-1", "abc", "" })
{
    Assert(!VirtualDesktopNumberPolicy.IsValidLegacyDesktopNumber(value),
        $"invalid legacy desktop number '{value}' is rejected");
}

foreach (var desktopCount in new[] { 1, 2, 3, 4, 5, 10, 32, 64 })
{
    var expectedIds = Enumerable.Range(0, desktopCount)
        .Select(_ => Guid.NewGuid())
        .ToArray();
    var registryBytes = expectedIds.SelectMany(id => id.ToByteArray()).ToArray();
    var parsedIds = VirtualDesktopIdParser.Parse(registryBytes);
    Assert(parsedIds.SequenceEqual(expectedIds),
        $"Windows VirtualDesktopIDs parser reads every GUID for {desktopCount} desktops");
}

foreach (var malformedIds in new byte[]?[] { null, [], new byte[15], new byte[17] })
{
    var rejected = false;
    try
    {
        _ = VirtualDesktopIdParser.Parse(malformedIds);
    }
    catch (InvalidOperationException)
    {
        rejected = true;
    }

    Assert(rejected, "malformed or empty VirtualDesktopIDs registry data is rejected safely");
}

var left = Screen(@"\\.\DISPLAY1", false, -1920, 0, 1920, 1080, "ID-LAPTOP", "Laptop panel");
var center = Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "ID-HKC", "External monitor A");
var right = Screen(@"\\.\DISPLAY5", false, 1920, 0, 1920, 1080, "ID-SAM", "External monitor B");
var threeMonitors = Topology(left, center, right);

var scattered = new[]
{
    Icon("right-top", 1934, 2, right.DeviceName),
    Icon("right-middle", 3530, 305, right.DeviceName),
    Icon("left", -1900, 100, left.DeviceName),
    Icon("center", 500, 400, center.DeviceName)
};

var captured = MonitorLayoutMapper.EnrichWithMonitorInfo(scattered, threeMonitors, out var captureUnmapped);
Assert(captureUnmapped.Count == 0, "capture assigns every icon to a real screen");
Assert(captured.Select(icon => icon.X).SequenceEqual(scattered.Select(icon => icon.X)), "capture never changes X coordinates");
Assert(captured.Select(icon => icon.Y).SequenceEqual(scattered.Select(icon => icon.Y)), "capture never changes Y coordinates");
Assert(captured[0].MonitorIdentity == "ID-SAM", "right-side icons retain physical monitor B identity");
Assert(captured[2].MonitorIdentity == "ID-LAPTOP", "left-side icons retain laptop panel identity");
Assert(captured[3].MonitorIdentity == "ID-HKC", "center icons retain physical monitor A identity");

var renamed = Topology(
    Screen(@"\\.\DISPLAY8", false, -1920, 0, 1920, 1080, "ID-LAPTOP", "Laptop panel"),
    Screen(@"\\.\DISPLAY9", true, 0, 0, 1920, 1080, "ID-HKC", "External monitor A"),
    Screen(@"\\.\DISPLAY7", false, 2000, 0, 1920, 1080, "ID-SAM", "External monitor B"));
Assert(MonitorLayoutMapper.HasSamePrimaryMonitor(threeMonitors, renamed), "GDI renumbering does not change Primary physical monitor identity");

var mappedAfterRename = MonitorLayoutMapper.MapToConnectedMonitors(
    captured,
    threeMonitors,
    renamed,
    out var unavailableAfterRename);
Assert(unavailableAfterRename.Count == 0, "all monitors are recognized after GDI renumbering");
Assert(mappedAfterRename[0].ScreenDeviceName == @"\\.\DISPLAY7", "icon targets the same physical monitor after GDI renumbering");
Assert(mappedAfterRename[0].X == 2014 && mappedAfterRename[0].Y == 2, "relative position is preserved on the same physical monitor after repositioning");
Assert(mappedAfterRename[1].X == 3610 && mappedAfterRename[1].Y == 305, "relative position is preserved for a second icon on that monitor");

var primaryChanged = Topology(
    Screen(@"\\.\DISPLAY1", true, -1920, 0, 1920, 1080, "ID-LAPTOP", "Laptop panel"),
    Screen(@"\\.\DISPLAY2", false, 0, 0, 1920, 1080, "ID-HKC", "External monitor A"),
    Screen(@"\\.\DISPLAY5", false, 1920, 0, 1920, 1080, "ID-SAM", "External monitor B"));
Assert(!MonitorLayoutMapper.HasSamePrimaryMonitor(threeMonitors, primaryChanged), "Primary-role changes are detected independently from physical monitor identity");
var restoredAfterPrimaryChange = MonitorLayoutMapper.MapToConnectedMonitors(
    captured,
    threeMonitors,
    primaryChanged,
    out var unavailableAfterPrimaryChange);
Assert(restoredAfterPrimaryChange.Count == captured.Count && unavailableAfterPrimaryChange.Count == 0,
    "changing Primary does not prevent restoration to each still-connected physical monitor");
Assert(restoredAfterPrimaryChange.Select(icon => icon.MonitorIdentity).OrderBy(value => value)
        .SequenceEqual(captured.Select(icon => icon.MonitorIdentity).OrderBy(value => value)),
    "Primary changes never redirect saved icons to a different physical monitor");

var laptopOnly = Topology(
    Screen(@"\\.\DISPLAY1", true, 0, 0, 1366, 768, "ID-LAPTOP", "Laptop panel"));
var laptopOnlyRestore = MonitorLayoutMapper.MapToConnectedMonitors(
    captured,
    threeMonitors,
    laptopOnly,
    out var unavailableExternal);
Assert(laptopOnlyRestore.Count == 1, "only icons saved on the still-connected laptop screen are restored");
Assert(unavailableExternal.Count == 3, "icons from disconnected external monitors are left to Windows");
Assert(laptopOnlyRestore.Single().MonitorIdentity == "ID-LAPTOP", "laptop icon remains assigned to the laptop physical screen");
Assert(Math.Abs(laptopOnlyRestore.Single().X - 14) <= 1 && Math.Abs(laptopOnlyRestore.Single().Y - 71) <= 1, "laptop icon scales proportionally to laptop resolution");

// v0.7.5 snapshots did not store physical monitor IDs. A known old GDI label
// for a disconnected monitor must not fall through to the only remaining screen.
var legacyThreeMonitors = Topology(
    Screen(@"\\.\DISPLAY1", false, -1920, 0, 1920, 1080, "", "Legacy laptop"),
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "", "Legacy external A"),
    Screen(@"\\.\DISPLAY5", false, 1920, 0, 1920, 1080, "", "Legacy external B"));
var legacyIcons = new[]
{
    Icon("legacy-laptop", -1900, 100, @"\\.\DISPLAY1"),
    Icon("legacy-external-a", 500, 400, @"\\.\DISPLAY2"),
    Icon("legacy-external-b", 1934, 2, @"\\.\DISPLAY5")
};
var legacyLaptopOnly = Topology(
    Screen(@"\\.\DISPLAY1", true, 0, 0, 1366, 768, "", "Legacy laptop panel"));
var legacyLaptopRestore = MonitorLayoutMapper.MapToConnectedMonitors(
    legacyIcons,
    legacyThreeMonitors,
    legacyLaptopOnly,
    out var unavailableLegacyExternal);
Assert(legacyLaptopRestore.Count == 1 && legacyLaptopRestore.Single().ItemKey == "legacy-laptop",
    "legacy single-monitor restore keeps only icons previously assigned to that same display");
Assert(unavailableLegacyExternal.Count == 2,
    "legacy icons from disconnected external monitors are never moved onto the laptop");

var legacyOffsetSnapshot = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "", "Legacy external"));
var legacyOffsetIcon = Icon("legacy-offset", 500, 400, @"\\.\DISPLAY2");
legacyOffsetIcon.ScreenRelativeX = 500;
legacyOffsetIcon.ScreenRelativeY = 400;
var legacyOffsetRestore = MonitorLayoutMapper.MapToConnectedMonitors(
    new[] { legacyOffsetIcon },
    legacyOffsetSnapshot,
    currentTopology: Topology(Screen(@"\\.\DISPLAY2", true, 0, 0, 2560, 1440, "", "Legacy external")),
    out var unavailableLegacyOffset).Single();
Assert(unavailableLegacyOffset.Count == 0, "legacy pixel-relative coordinates remain usable when normalized ratios are absent");
Assert(legacyOffsetRestore.X == 667 && legacyOffsetRestore.Y == 533,
    "legacy pixel-relative coordinates scale correctly to the same monitor at a new resolution");

var primaryOnly = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "ID-HKC", "External monitor A"));
var primaryOnlyRestore = MonitorLayoutMapper.MapToConnectedMonitors(
    captured,
    threeMonitors,
    primaryOnly,
    out var unavailableOtherScreens);
Assert(primaryOnlyRestore.Count == 1, "only the saved icons for the connected primary display are restored");
Assert(primaryOnlyRestore.Single().MonitorIdentity == "ID-HKC", "icons are not moved from disconnected screens onto the Primary display");
Assert(unavailableOtherScreens.Count == 3, "icons belonging to absent screens are not remapped to Primary");

var wrongPhysicalMonitor = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "ID-DIFFERENT", "Different physical monitor"));
var wrongMonitorRestore = MonitorLayoutMapper.MapToConnectedMonitors(
    captured.Where(icon => icon.MonitorIdentity == "ID-HKC").ToList(),
    threeMonitors,
    wrongPhysicalMonitor,
    out var wrongMonitorUnavailable);
Assert(wrongMonitorRestore.Count == 0 && wrongMonitorUnavailable.Count == 1, "same GDI name cannot redirect an icon to a different physical monitor");

var inconsistentSourceTopology = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "ID-OTHER", "Different source display"));
var knownIdentityIcon = Icon("known-identity", 960, 540, @"\\.\DISPLAY2");
knownIdentityIcon.MonitorIdentity = "ID-HKC";
knownIdentityIcon.ScreenRelativeXRatio = 0.5;
knownIdentityIcon.ScreenRelativeYRatio = 0.5;
var identityBasedRestore = MonitorLayoutMapper.MapToConnectedMonitors(
    new[] { knownIdentityIcon },
    inconsistentSourceTopology,
    primaryOnly,
    out var identityBasedUnavailable);
Assert(identityBasedRestore.Count == 1 && identityBasedUnavailable.Count == 0,
    "a saved physical identity is not replaced by a conflicting source GDI label");
Assert(identityBasedRestore.Single().X == 960 && identityBasedRestore.Single().Y == 540,
    "stored relative ratios are used when the matching source monitor geometry is unavailable");

var identityWithoutCurrentIdentity = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "", "Unknown identity display"));
var knownIdentityUnavailable = MonitorLayoutMapper.MapToConnectedMonitors(
    captured.Where(icon => icon.MonitorIdentity == "ID-HKC").ToList(),
    threeMonitors,
    identityWithoutCurrentIdentity,
    out var unavailableWithoutCurrentIdentity);
Assert(knownIdentityUnavailable.Count == 0 && unavailableWithoutCurrentIdentity.Count == 1,
    "a known physical identity is not downgraded to GDI-only matching");

var oldSnapshot = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "", "Legacy display"));
var oldIcon = Icon("legacy", 960, 540, @"\\.\DISPLAY2");
var oldRestore = MonitorLayoutMapper.MapToConnectedMonitors(
    new[] { oldIcon },
    oldSnapshot,
    primaryOnly,
    out var oldUnavailable);
Assert(oldRestore.Count == 0 && oldUnavailable.Count == 1,
    "legacy GDI labels cannot identify a known physical monitor after upgrade");

var legacyNoIdentityCurrent = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "", "Legacy display"));
var oldRestoreWithoutPhysicalIds = MonitorLayoutMapper.MapToConnectedMonitors(
    new[] { oldIcon },
    oldSnapshot,
    legacyNoIdentityCurrent,
    out var oldUnavailableWithoutPhysicalIds);
Assert(oldRestoreWithoutPhysicalIds.Count == 1 && oldUnavailableWithoutPhysicalIds.Count == 0,
    "legacy GDI fallback remains available only when both topologies lack physical identities");

var gapTopology = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 1920, 1080, "ID-HKC", "External monitor A"),
    Screen(@"\\.\DISPLAY5", false, 2000, 0, 1920, 1080, "ID-SAM", "External monitor B"));
var gapIcon = Icon("gap", 1950, 500, "");
_ = MonitorLayoutMapper.EnrichWithMonitorInfo(new[] { gapIcon }, gapTopology, out var gapUnmapped);
Assert(gapUnmapped.Count == 1, "icons in a virtual-screen gap are not assigned to a guessed monitor");

var changedResolution = Topology(
    Screen(@"\\.\DISPLAY2", true, 0, 0, 2560, 1440, "ID-HKC", "External monitor A"));
var centerIcon = captured.Single(icon => icon.MonitorIdentity == "ID-HKC");
var scaled = MonitorLayoutMapper.MapToConnectedMonitors(
    new[] { centerIcon },
    threeMonitors,
    changedResolution,
    out var scaledUnavailable).Single();
Assert(scaledUnavailable.Count == 0, "same physical monitor can be adapted to a new resolution");
Assert(scaled.X == 667 && scaled.Y == 533, "relative icon coordinates scale with the monitor resolution");

if (string.Equals(
        Environment.GetEnvironmentVariable("DESKREALM_RUN_DISPLAY_INTEGRATION_TESTS"),
        "1",
        StringComparison.Ordinal))
{
    var liveTopology = DisplayTopologyService.Capture();
    Assert(liveTopology.Screens.Count >= 1, "live Windows display topology can be captured");
    Assert(liveTopology.Screens.Count(screen => screen.Primary) == 1, "live Windows topology reports exactly one Primary monitor");
    Assert(liveTopology.Screens.Any(screen => !string.IsNullOrWhiteSpace(screen.MonitorIdentity)),
        "live CCD query returns at least one physical monitor identity");

    foreach (var screen in liveTopology.Screens)
    {
        Console.WriteLine(
            $"LIVE DISPLAY: {screen.DeviceName} | Primary={screen.Primary} | {screen.MonitorFriendlyName} | {screen.MonitorIdentity}");
    }
}
else
{
    Console.WriteLine("SKIP: live display integration checks (set DESKREALM_RUN_DISPLAY_INTEGRATION_TESTS=1 to enable).");
}

var backupTestRoot = Path.Combine(Path.GetTempPath(), "DeskRealm-DeletedDesktop-Tests", Guid.NewGuid().ToString("N"));
try
{
    var documentsRoot = Path.Combine(backupTestRoot, "Documents");
    var realmPath = Path.Combine(backupTestRoot, "Realms", "Desktop 5");
    var layoutPath = Path.Combine(backupTestRoot, "Layouts", Guid.NewGuid().ToString("N") + ".json");
    var wallpaperPath = Path.Combine(backupTestRoot, "Wallpapers", "desktop-wallpaper.png");
    var deletedDesktopId = Guid.NewGuid();

    Directory.CreateDirectory(realmPath);
    Directory.CreateDirectory(Path.Combine(realmPath, "Nested"));
    Directory.CreateDirectory(Path.GetDirectoryName(layoutPath)!);
    Directory.CreateDirectory(Path.GetDirectoryName(wallpaperPath)!);
    File.WriteAllText(Path.Combine(realmPath, "test-file.txt"), "old desktop file");
    File.WriteAllText(Path.Combine(realmPath, "Nested", "nested-file.txt"), "nested old desktop file");
    File.WriteAllText(layoutPath, "{ \"version\": 4, \"icons\": [] }");
    File.WriteAllBytes(wallpaperPath, [1, 2, 3, 4, 5, 6]);

    var backupPath = DeletedRealmBackupService.CreateBackup(
        documentsRoot,
        deletedDesktopId,
        "Desktop 5",
        realmPath,
        layoutPath,
        wallpaperPath,
        includeRealmFolder: true);

    Assert(!string.IsNullOrWhiteSpace(backupPath), "deleted desktop creates a Documents recovery backup");
    Assert(File.Exists(Path.Combine(backupPath!, "Desktop", "test-file.txt")), "recovery backup includes desktop files");
    Assert(File.Exists(Path.Combine(backupPath!, "Desktop", "Nested", "nested-file.txt")), "recovery backup includes nested folders");
    Assert(File.Exists(Path.Combine(backupPath!, "IconLayout.json")), "recovery backup includes the saved icon layout");
    Assert(File.Exists(Path.Combine(backupPath!, "Wallpaper", "desktop-wallpaper.png")), "recovery backup includes the desktop wallpaper");

    DeletedRealmBackupService.CompleteBackup(
        backupPath,
        realmPath,
        layoutPath,
        retireRealmFolder: true);

    Assert(!Directory.Exists(realmPath), "completed deletion retires the old managed desktop folder");
    Assert(!File.Exists(layoutPath), "completed deletion removes the old active icon-layout file");

    Directory.CreateDirectory(realmPath);
    var freshFile = Path.Combine(realmPath, "fresh-desktop.txt");
    File.WriteAllText(freshFile, "new desktop data");
    var repeatedBackup = DeletedRealmBackupService.CreateBackup(
        documentsRoot,
        deletedDesktopId,
        "Desktop 5",
        realmPath,
        layoutPath,
        wallpaperPath,
        includeRealmFolder: true);

    Assert(string.Equals(backupPath, repeatedBackup, StringComparison.OrdinalIgnoreCase),
        "repeated cleanup reuses the completed backup for the same deleted desktop");
    Assert(File.Exists(freshFile),
        "a newly created desktop folder is never deleted by an old completed backup");
    Assert(File.ReadAllText(Path.Combine(backupPath!, "Desktop", "test-file.txt")) == "old desktop file",
        "the old desktop recovery copy remains unchanged after a new desktop is created");

    var activeRealmPath = Path.Combine(backupTestRoot, "Realms", "Active Desktop");
    var activeLayoutPath = Path.Combine(backupTestRoot, "Layouts", Guid.NewGuid().ToString("N") + ".json");
    Directory.CreateDirectory(activeRealmPath);
    Directory.CreateDirectory(Path.GetDirectoryName(activeLayoutPath)!);
    File.WriteAllText(Path.Combine(activeRealmPath, "keep-this-file.txt"), "active desktop data");
    File.WriteAllText(activeLayoutPath, "{ \"version\": 4, \"icons\": [] }");

    var activeBackupPath = DeletedRealmBackupService.CreateBackup(
        documentsRoot,
        Guid.NewGuid(),
        "Active Desktop",
        activeRealmPath,
        activeLayoutPath,
        wallpaperPath: null,
        includeRealmFolder: false);
    DeletedRealmBackupService.CompleteBackup(
        activeBackupPath,
        activeRealmPath,
        activeLayoutPath,
        retireRealmFolder: false);

    Assert(Directory.Exists(activeRealmPath) && File.Exists(Path.Combine(activeRealmPath, "keep-this-file.txt")),
        "legacy archive migration never moves a folder still used by a live desktop");
    Assert(!File.Exists(activeLayoutPath), "legacy archived layout is removed after its backup is verified");
    Assert(!Directory.Exists(Path.Combine(activeBackupPath!, "Desktop")),
        "legacy archive migration does not copy a live desktop folder into the deleted-desktop backup");
}
finally
{
    if (Directory.Exists(backupTestRoot))
    {
        Directory.Delete(backupTestRoot, recursive: true);
    }
}

Console.WriteLine("All per-monitor layout and deleted-desktop backup tests passed.");

static void Assert(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAILED: " + name);
    Console.WriteLine("PASS: " + name);
}

static DesktopIconPosition Icon(string key, int x, int y, string device)
    => new()
    {
        ItemKey = key,
        DisplayName = key,
        ShellDisplayName = key,
        ScreenDeviceName = device,
        X = x,
        Y = y
    };

static DisplayScreenInfo Screen(
    string device, bool primary, int x, int y, int width, int height,
    string monitorIdentity, string friendlyName)
    => new()
    {
        DeviceName = device,
        Primary = primary,
        BoundsX = x,
        BoundsY = y,
        BoundsWidth = width,
        BoundsHeight = height,
        WorkingX = x,
        WorkingY = y,
        WorkingWidth = width,
        WorkingHeight = height - 40,
        EffectiveDpiX = 96,
        EffectiveDpiY = 96,
        ScalePercent = 100,
        Orientation = width >= height ? "landscape" : "portrait",
        MonitorIdentity = monitorIdentity,
        MonitorFriendlyName = friendlyName
    };

static DisplayTopologySnapshot Topology(params DisplayScreenInfo[] screens)
    => new()
    {
        Screens = screens.ToList(),
        VirtualBoundsX = screens.Min(screen => screen.BoundsX),
        VirtualBoundsY = screens.Min(screen => screen.BoundsY),
        VirtualBoundsWidth = screens.Max(screen => screen.BoundsX + screen.BoundsWidth) - screens.Min(screen => screen.BoundsX),
        VirtualBoundsHeight = screens.Max(screen => screen.BoundsY + screen.BoundsHeight) - screens.Min(screen => screen.BoundsY)
    };

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
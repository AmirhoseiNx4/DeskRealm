namespace DeskRealm.App.Services;

/// <summary>
/// Captures and restores each icon on the same physical monitor.
/// Windows remains responsible for choosing the Primary display and for its native
/// icon movement when that Primary display changes.
/// </summary>
internal static class MonitorLayoutMapper
{
    public static List<DesktopIconPosition> EnrichWithMonitorInfo(
        IEnumerable<DesktopIconPosition> icons,
        DisplayTopologySnapshot topology,
        out List<DesktopIconPosition> unmapped)
    {
        ArgumentNullException.ThrowIfNull(icons);
        ArgumentNullException.ThrowIfNull(topology);

        unmapped = [];
        var result = new List<DesktopIconPosition>();

        foreach (var icon in icons)
        {
            var screen = FindScreenForPoint(icon.X, icon.Y, topology);
            if (screen is null)
            {
                unmapped.Add(icon);
                continue;
            }

            var mapped = Clone(icon);
            mapped.ScreenDeviceName = screen.DeviceName;
            mapped.MonitorIdentity = screen.MonitorIdentity;
            mapped.ScreenRelativeX = icon.X - screen.BoundsX;
            mapped.ScreenRelativeY = icon.Y - screen.BoundsY;
            mapped.ScreenRelativeXRatio = screen.BoundsWidth <= 0
                ? 0
                : ClampRatio(mapped.ScreenRelativeX / (double)screen.BoundsWidth);
            mapped.ScreenRelativeYRatio = screen.BoundsHeight <= 0
                ? 0
                : ClampRatio(mapped.ScreenRelativeY / (double)screen.BoundsHeight);
            result.Add(mapped);
        }

        return result;
    }

    /// <summary>
    /// Maps saved coordinates only to the same physical monitor. If that monitor is
    /// disconnected or cannot be identified safely, its icons are omitted from this
    /// restore pass and left under Windows Explorer's control.
    /// </summary>
    public static List<DesktopIconPosition> MapToConnectedMonitors(
        IReadOnlyList<DesktopIconPosition> icons,
        DisplayTopologySnapshot? sourceTopology,
        DisplayTopologySnapshot currentTopology,
        out List<DesktopIconPosition> unavailable)
    {
        ArgumentNullException.ThrowIfNull(icons);
        ArgumentNullException.ThrowIfNull(currentTopology);

        unavailable = [];
        var result = new List<DesktopIconPosition>(icons.Count);

        foreach (var icon in icons)
        {
            var sourceScreen = FindSourceScreen(icon, sourceTopology);
            var targetScreen = FindTargetScreen(icon, sourceScreen, currentTopology);
            if (targetScreen is null ||
                !TryGetRelativePosition(icon, sourceScreen, targetScreen, currentTopology, out var relativeX, out var relativeY))
            {
                unavailable.Add(icon);
                continue;
            }

            var x = targetScreen.BoundsX +
                (int)Math.Round(relativeX * Math.Max(0, targetScreen.BoundsWidth));
            var y = targetScreen.BoundsY +
                (int)Math.Round(relativeY * Math.Max(0, targetScreen.BoundsHeight));

            var workX = targetScreen.WorkingWidth > 0 ? targetScreen.WorkingX : targetScreen.BoundsX;
            var workY = targetScreen.WorkingHeight > 0 ? targetScreen.WorkingY : targetScreen.BoundsY;
            var workWidth = targetScreen.WorkingWidth > 0 ? targetScreen.WorkingWidth : targetScreen.BoundsWidth;
            var workHeight = targetScreen.WorkingHeight > 0 ? targetScreen.WorkingHeight : targetScreen.BoundsHeight;

            x = Math.Clamp(x, workX, workX + Math.Max(0, workWidth - 1));
            y = Math.Clamp(y, workY, workY + Math.Max(0, workHeight - 1));

            var mapped = Clone(icon);
            mapped.X = x;
            mapped.Y = y;
            mapped.ScreenDeviceName = targetScreen.DeviceName;
            mapped.MonitorIdentity = targetScreen.MonitorIdentity;
            mapped.ScreenRelativeX = x - targetScreen.BoundsX;
            mapped.ScreenRelativeY = y - targetScreen.BoundsY;
            mapped.ScreenRelativeXRatio = targetScreen.BoundsWidth <= 0
                ? 0
                : ClampRatio(mapped.ScreenRelativeX / (double)targetScreen.BoundsWidth);
            mapped.ScreenRelativeYRatio = targetScreen.BoundsHeight <= 0
                ? 0
                : ClampRatio(mapped.ScreenRelativeY / (double)targetScreen.BoundsHeight);
            result.Add(mapped);
        }

        return result;
    }

    public static bool HasSamePrimaryMonitor(
        DisplayTopologySnapshot? sourceTopology,
        DisplayTopologySnapshot currentTopology)
    {
        if (sourceTopology is null)
        {
            return false;
        }

        var sourcePrimary = sourceTopology.Screens.SingleOrDefault(screen => screen.Primary);
        var currentPrimary = currentTopology.Screens.SingleOrDefault(screen => screen.Primary);
        return sourcePrimary is not null &&
            currentPrimary is not null &&
            AreSamePhysicalMonitor(sourcePrimary, currentPrimary);
    }

    public static int CountMatchingMonitors(
        DisplayTopologySnapshot? sourceTopology,
        DisplayTopologySnapshot currentTopology)
    {
        if (sourceTopology is null)
        {
            return 0;
        }

        return currentTopology.Screens.Count(currentScreen =>
            sourceTopology.Screens.Any(sourceScreen =>
                AreSamePhysicalMonitor(sourceScreen, currentScreen)));
    }

    private static DisplayScreenInfo? FindScreenForPoint(
        int x,
        int y,
        DisplayTopologySnapshot topology)
        => topology.Screens.FirstOrDefault(screen =>
            x >= screen.BoundsX &&
            x < screen.BoundsX + screen.BoundsWidth &&
            y >= screen.BoundsY &&
            y < screen.BoundsY + screen.BoundsHeight);

    private static DisplayScreenInfo? FindSourceScreen(
        DesktopIconPosition icon,
        DisplayTopologySnapshot? sourceTopology)
    {
        if (sourceTopology is null || sourceTopology.Screens.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(icon.MonitorIdentity))
        {
            // A stored physical identity must never fall back to a recycled GDI label.
            // If its source geometry is unavailable, the caller may use stored ratios;
            // it must not borrow the bounds of a different physical monitor.
            return sourceTopology.Screens.FirstOrDefault(screen =>
                string.Equals(
                    screen.MonitorIdentity,
                    icon.MonitorIdentity,
                    StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(icon.ScreenDeviceName))
        {
            var byDeviceName = sourceTopology.Screens.FirstOrDefault(screen =>
                string.Equals(
                    screen.DeviceName,
                    icon.ScreenDeviceName,
                    StringComparison.OrdinalIgnoreCase));
            if (byDeviceName is not null)
            {
                return byDeviceName;
            }
        }

        return FindScreenForPoint(icon.X, icon.Y, sourceTopology);
    }

    private static DisplayScreenInfo? FindTargetScreen(
        DesktopIconPosition icon,
        DisplayScreenInfo? sourceScreen,
        DisplayTopologySnapshot currentTopology)
    {
        var sourceIdentity = !string.IsNullOrWhiteSpace(icon.MonitorIdentity)
            ? icon.MonitorIdentity
            : sourceScreen?.MonitorIdentity ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(sourceIdentity))
        {
            var identityMatches = currentTopology.Screens
                .Where(screen => string.Equals(
                    screen.MonitorIdentity,
                    sourceIdentity,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (identityMatches.Count == 1)
            {
                return identityMatches[0];
            }

            if (identityMatches.Count > 1)
            {
                return null;
            }

            // A saved physical identity that is not present in the current topology
            // must never be redirected by a recycled GDI label such as DISPLAY2.
            return null;
        }

        var sourceDeviceName = !string.IsNullOrWhiteSpace(icon.ScreenDeviceName)
            ? icon.ScreenDeviceName
            : sourceScreen?.DeviceName ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(sourceDeviceName))
        {
            var nameMatches = currentTopology.Screens
                .Where(screen => string.Equals(
                    screen.DeviceName,
                    sourceDeviceName,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (nameMatches.Count == 1)
            {
                // A legacy GDI-only record may match another GDI-only display, but
                // must not be assigned to a display whose physical identity is known.
                return string.IsNullOrWhiteSpace(nameMatches[0].MonitorIdentity)
                    ? nameMatches[0]
                    : null;
            }

            if (nameMatches.Count > 1)
            {
                return null;
            }

            // A known legacy GDI source that is not connected is still a known
            // different display. Do not send its icons to the only remaining screen.
            return null;
        }

        // Only truly legacy records with no monitor identity and no GDI name
        // may use the single-screen fallback.
        if (currentTopology.Screens.Count == 1)
        {
            return currentTopology.Screens[0];
        }

        return null;
    }

    private static bool TryGetRelativePosition(
        DesktopIconPosition icon,
        DisplayScreenInfo? sourceScreen,
        DisplayScreenInfo targetScreen,
        DisplayTopologySnapshot currentTopology,
        out double relativeX,
        out double relativeY)
    {
        if (sourceScreen is not null &&
            sourceScreen.BoundsWidth > 0 &&
            sourceScreen.BoundsHeight > 0)
        {
            if (HasUsableStoredRatios(icon) &&
                (icon.ScreenRelativeXRatio != 0 || icon.ScreenRelativeYRatio != 0))
            {
                relativeX = ClampRatio(icon.ScreenRelativeXRatio);
                relativeY = ClampRatio(icon.ScreenRelativeYRatio);
            }
            else if (icon.ScreenRelativeX != 0 || icon.ScreenRelativeY != 0)
            {
                // Older snapshots may contain pixel offsets but no normalized ratios.
                relativeX = ClampRatio(icon.ScreenRelativeX / (double)sourceScreen.BoundsWidth);
                relativeY = ClampRatio(icon.ScreenRelativeY / (double)sourceScreen.BoundsHeight);
            }
            else
            {
                relativeX = ClampRatio((icon.X - sourceScreen.BoundsX) / (double)sourceScreen.BoundsWidth);
                relativeY = ClampRatio((icon.Y - sourceScreen.BoundsY) / (double)sourceScreen.BoundsHeight);
            }

            return true;
        }

        if (HasUsableStoredRatios(icon) &&
            (!string.IsNullOrWhiteSpace(icon.MonitorIdentity) ||
             !string.IsNullOrWhiteSpace(icon.ScreenDeviceName)))
        {
            relativeX = ClampRatio(icon.ScreenRelativeXRatio);
            relativeY = ClampRatio(icon.ScreenRelativeYRatio);
            return true;
        }

        if (currentTopology.Screens.Count == 1 &&
            targetScreen.BoundsWidth > 0 &&
            targetScreen.BoundsHeight > 0 &&
            icon.X >= targetScreen.BoundsX &&
            icon.X < targetScreen.BoundsX + targetScreen.BoundsWidth &&
            icon.Y >= targetScreen.BoundsY &&
            icon.Y < targetScreen.BoundsY + targetScreen.BoundsHeight)
        {
            relativeX = ClampRatio((icon.X - targetScreen.BoundsX) / (double)targetScreen.BoundsWidth);
            relativeY = ClampRatio((icon.Y - targetScreen.BoundsY) / (double)targetScreen.BoundsHeight);
            return true;
        }

        relativeX = 0;
        relativeY = 0;
        return false;
    }

    public static bool AreSamePhysicalMonitor(
        DisplayScreenInfo left,
        DisplayScreenInfo right)
    {
        var leftHasIdentity = !string.IsNullOrWhiteSpace(left.MonitorIdentity);
        var rightHasIdentity = !string.IsNullOrWhiteSpace(right.MonitorIdentity);

        if (leftHasIdentity || rightHasIdentity)
        {
            return leftHasIdentity &&
                rightHasIdentity &&
                string.Equals(
                    left.MonitorIdentity,
                    right.MonitorIdentity,
                    StringComparison.OrdinalIgnoreCase);
        }

        // GDI names are a best-effort fallback only when neither snapshot has
        // physical identity data. They are never allowed to override known identity.
        return !string.IsNullOrWhiteSpace(left.DeviceName) &&
            !string.IsNullOrWhiteSpace(right.DeviceName) &&
            string.Equals(left.DeviceName, right.DeviceName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasUsableStoredRatios(DesktopIconPosition icon)
        => double.IsFinite(icon.ScreenRelativeXRatio) &&
           double.IsFinite(icon.ScreenRelativeYRatio) &&
           icon.ScreenRelativeXRatio >= 0 &&
           icon.ScreenRelativeXRatio <= 1 &&
           icon.ScreenRelativeYRatio >= 0 &&
           icon.ScreenRelativeYRatio <= 1;

    private static double ClampRatio(double value)
        => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;

    private static DesktopIconPosition Clone(DesktopIconPosition icon)
        => new()
        {
            ItemKey = icon.ItemKey,
            DisplayName = icon.DisplayName,
            ShellDisplayName = icon.ShellDisplayName,
            ShellParsingName = icon.ShellParsingName,
            IdentityKeys = icon.IdentityKeys?.ToList() ?? [],
            X = icon.X,
            Y = icon.Y,
            ScreenDeviceName = icon.ScreenDeviceName,
            MonitorIdentity = icon.MonitorIdentity,
            ScreenRelativeX = icon.ScreenRelativeX,
            ScreenRelativeY = icon.ScreenRelativeY,
            ScreenRelativeXRatio = icon.ScreenRelativeXRatio,
            ScreenRelativeYRatio = icon.ScreenRelativeYRatio
        };
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
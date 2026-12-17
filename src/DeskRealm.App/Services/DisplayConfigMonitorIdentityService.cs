using System.Runtime.InteropServices;

namespace DeskRealm.App.Services;

/// <summary>
/// Resolves each GDI display source (for example \\.\\DISPLAY2) to the
/// physical monitor target reported by Windows Display Configuration (CCD).
/// The target device path is stable across most display renumbering and layout changes.
/// </summary>
internal static class DisplayConfigMonitorIdentityService
{
    private const uint QdcOnlyActivePaths = 0x00000002;
    private const int ErrorInsufficientBuffer = 122;
    private const int GetSourceName = 1;
    private const int GetTargetName = 2;

    public static IReadOnlyDictionary<string, DisplayMonitorIdentity> Capture()
    {
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var bufferResult = GetDisplayConfigBufferSizes(
                    QdcOnlyActivePaths,
                    out var pathCount,
                    out var modeCount);
                if (bufferResult != 0)
                {
                    return new Dictionary<string, DisplayMonitorIdentity>(StringComparer.OrdinalIgnoreCase);
                }

                var paths = new DisplayConfigPathInfo[Math.Max(1, (int)pathCount)];
                var modes = new DisplayConfigModeInfo[Math.Max(1, (int)modeCount)];
                var actualPathCount = pathCount;
                var actualModeCount = modeCount;

                var queryResult = QueryDisplayConfig(
                    QdcOnlyActivePaths,
                    ref actualPathCount,
                    paths,
                    ref actualModeCount,
                    modes,
                    IntPtr.Zero);

                if (queryResult == ErrorInsufficientBuffer)
                {
                    continue;
                }

                if (queryResult != 0)
                {
                    return new Dictionary<string, DisplayMonitorIdentity>(StringComparer.OrdinalIgnoreCase);
                }

                var targetsBySource = new Dictionary<string, List<DisplayMonitorIdentity>>(
                    StringComparer.OrdinalIgnoreCase);

                for (var index = 0; index < actualPathCount; index++)
                {
                    var path = paths[index];
                    if (!TryGetSourceName(path.SourceInfo, out var sourceName) ||
                        string.IsNullOrWhiteSpace(sourceName))
                    {
                        continue;
                    }

                    if (!TryGetTargetName(path.TargetInfo, out var target))
                    {
                        continue;
                    }

                    var identity = target.MonitorDevicePath?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(identity))
                    {
                        if (target.EdidManufactureId == 0 && target.EdidProductCodeId == 0)
                        {
                            // Without a device path or EDID identifiers, do not manufacture
                            // a shared identity that could collide with another monitor.
                            continue;
                        }

                        identity = $"edid:{target.EdidManufactureId:X4}:{target.EdidProductCodeId:X4}:connector:{target.ConnectorInstance}";
                    }

                    if (!targetsBySource.TryGetValue(sourceName, out var targets))
                    {
                        targets = [];
                        targetsBySource.Add(sourceName, targets);
                    }

                    if (!targets.Any(existing => string.Equals(
                            existing.Identity,
                            identity,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        targets.Add(new DisplayMonitorIdentity(
                            identity,
                            target.MonitorFriendlyDeviceName?.Trim() ?? string.Empty));
                    }
                }

                return targetsBySource.ToDictionary(
                    pair => pair.Key,
                    pair => new DisplayMonitorIdentity(
                        string.Join("||", pair.Value
                            .Select(target => target.Identity)
                            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)),
                        string.Join(" + ", pair.Value
                            .Select(target => target.FriendlyName)
                            .Where(value => !string.IsNullOrWhiteSpace(value))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase))),
                    StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (DllNotFoundException)
        {
            // Older or restricted graphics stacks may not expose the CCD APIs.
        }
        catch (EntryPointNotFoundException)
        {
            // Keep the application usable and let the caller use conservative GDI-name matching.
        }
        catch (ExternalException)
        {
            // A transient display reconfiguration can invalidate a CCD query.
        }
        catch (ArgumentException)
        {
            // A driver may return an unsupported display path; do not guess its identity.
        }

        return new Dictionary<string, DisplayMonitorIdentity>(StringComparer.OrdinalIgnoreCase);
    }

    private static bool TryGetSourceName(
        DisplayConfigPathSourceInfo source,
        out string deviceName)
    {
        var request = new DisplayConfigSourceDeviceName
        {
            Header = new DisplayConfigDeviceInfoHeader
            {
                Type = GetSourceName,
                Size = (uint)Marshal.SizeOf<DisplayConfigSourceDeviceName>(),
                AdapterId = source.AdapterId,
                Id = source.Id
            },
            ViewGdiDeviceName = string.Empty
        };

        if (DisplayConfigGetDeviceInfo(ref request) != 0)
        {
            deviceName = string.Empty;
            return false;
        }

        deviceName = request.ViewGdiDeviceName?.Trim() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(deviceName);
    }

    private static bool TryGetTargetName(
        DisplayConfigPathTargetInfo target,
        out DisplayConfigTargetDeviceName deviceName)
    {
        deviceName = new DisplayConfigTargetDeviceName
        {
            Header = new DisplayConfigDeviceInfoHeader
            {
                Type = GetTargetName,
                Size = (uint)Marshal.SizeOf<DisplayConfigTargetDeviceName>(),
                AdapterId = target.AdapterId,
                Id = target.Id
            },
            MonitorFriendlyDeviceName = string.Empty,
            MonitorDevicePath = string.Empty
        };

        return DisplayConfigGetDeviceInfo(ref deviceName) == 0;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetDisplayConfigBufferSizes(
        uint flags,
        out uint numberOfPathArrayElements,
        out uint numberOfModeInfoArrayElements);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int QueryDisplayConfig(
        uint flags,
        ref uint numberOfPathArrayElements,
        [Out] DisplayConfigPathInfo[] pathArray,
        ref uint numberOfModeInfoArrayElements,
        [Out] DisplayConfigModeInfo[] modeInfoArray,
        IntPtr currentTopologyId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int DisplayConfigGetDeviceInfo(
        ref DisplayConfigSourceDeviceName requestPacket);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int DisplayConfigGetDeviceInfo(
        ref DisplayConfigTargetDeviceName requestPacket);

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigLuid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathSourceInfo
    {
        public DisplayConfigLuid AdapterId;
        public uint Id;
        public uint ModeInfoIndex;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigRational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathTargetInfo
    {
        public DisplayConfigLuid AdapterId;
        public uint Id;
        public uint ModeInfoIndex;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public DisplayConfigRational RefreshRate;
        public uint ScanLineOrdering;
        public int TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathInfo
    {
        public DisplayConfigPathSourceInfo SourceInfo;
        public DisplayConfigPathTargetInfo TargetInfo;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Explicit, Size = 48)]
    private struct DisplayConfigModeInfoUnion
    {
        [FieldOffset(0)]
        public ulong FirstValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigModeInfo
    {
        public uint InfoType;
        public uint Id;
        public DisplayConfigLuid AdapterId;
        public DisplayConfigModeInfoUnion ModeInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigDeviceInfoHeader
    {
        public uint Type;
        public uint Size;
        public DisplayConfigLuid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigSourceDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string ViewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigTargetDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string MonitorFriendlyDeviceName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;
    }
}

internal sealed record DisplayMonitorIdentity(string Identity, string FriendlyName);

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
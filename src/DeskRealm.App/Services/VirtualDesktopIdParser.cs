using System;
using System.Collections.Generic;

namespace DeskRealm.App.Services;

/// <summary>
/// Parses the complete Windows VirtualDesktopIDs registry value. Each desktop
/// is represented by one 16-byte GUID; the parser deliberately has no count cap.
/// </summary>
internal static class VirtualDesktopIdParser
{
    public static IReadOnlyList<Guid> Parse(byte[]? ids)
    {
        if (ids is null || ids.Length < 16)
        {
            throw new InvalidOperationException(
                "VirtualDesktopIDs is missing or empty. Open Win+Tab and create at least one virtual desktop.");
        }

        if (ids.Length % 16 != 0)
        {
            throw new InvalidOperationException(
                $"Invalid VirtualDesktopIDs: length {ids.Length}, expected multiple of 16.");
        }

        var desktopIds = new List<Guid>(ids.Length / 16);
        for (var offset = 0; offset < ids.Length; offset += 16)
        {
            desktopIds.Add(new Guid(ids.AsSpan(offset, 16)));
        }

        return desktopIds;
    }
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
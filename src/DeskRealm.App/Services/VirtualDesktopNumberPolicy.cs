using System.Globalization;

namespace DeskRealm.App.Services;

/// <summary>
/// Validates legacy number-based hotkey keys without imposing an application
/// desktop-count limit. Current runtime identity is always a Windows GUID.
/// </summary>
internal static class VirtualDesktopNumberPolicy
{
    public static bool IsValidLegacyDesktopNumber(string? value)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) &&
               number > 0;
    }
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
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

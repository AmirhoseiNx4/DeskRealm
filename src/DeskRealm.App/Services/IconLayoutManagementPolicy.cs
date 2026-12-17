using System;
using System.Collections.Generic;
using System.IO;

namespace DeskRealm.App.Services;

/// <summary>
/// Defines which virtual desktop owns the user's original Windows Desktop and
/// which folders are safe for DeskRealm to manage. No desktop number or name is
/// used as identity; the immutable Windows GUID and canonical folder paths are.
/// </summary>
internal static class IconLayoutManagementPolicy
{
    public static bool IsNativeDesktopPath(string? realmPath, string? originalDesktopPath)
    {
        if (string.IsNullOrWhiteSpace(realmPath) ||
            string.IsNullOrWhiteSpace(originalDesktopPath) ||
            !Path.IsPathFullyQualified(realmPath) ||
            !Path.IsPathFullyQualified(originalDesktopPath))
        {
            return false;
        }

        try
        {
            var candidate = NormalizePath(realmPath);
            var original = NormalizePath(originalDesktopPath);
            return string.Equals(candidate, original, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }

    public static bool IsNativeDesktopAssignment(
        Guid desktopId,
        IReadOnlyDictionary<string, string>? assignments,
        string? originalDesktopPath)
    {
        if (desktopId == Guid.Empty || assignments is null)
        {
            return false;
        }

        return assignments.TryGetValue(desktopId.ToString("B"), out var assignment) &&
               IsNativeDesktopPath(assignment, originalDesktopPath);
    }

    public static bool IsManagedRealmPath(
        string? realmPath,
        string? managedRealmsRoot,
        string? originalDesktopPath)
    {
        if (string.IsNullOrWhiteSpace(realmPath) ||
            string.IsNullOrWhiteSpace(managedRealmsRoot) ||
            !Path.IsPathFullyQualified(realmPath) ||
            !Path.IsPathFullyQualified(managedRealmsRoot))
        {
            return false;
        }

        try
        {
            var candidate = NormalizePath(realmPath);
            var root = NormalizePath(managedRealmsRoot);

            if (string.Equals(candidate, root, StringComparison.OrdinalIgnoreCase) ||
                IsNativeDesktopPath(candidate, originalDesktopPath))
            {
                return false;
            }

            var rootPrefix = root + Path.DirectorySeparatorChar;
            return candidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static string NormalizePath(string path)
    {
        return Path.GetFullPath(path).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
    }
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
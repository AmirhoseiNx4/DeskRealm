using System.Security.Cryptography;
using System.Text.Json;

namespace DeskRealm.App.Services;

/// <summary>
/// Creates a user-visible recovery copy before a deleted virtual desktop's
/// managed folder and icon-layout file are retired.
/// </summary>
internal static class DeletedRealmBackupService
{
    private const string BackupFolderName = "DeskRealm Backups";
    private const string ManifestFileName = "backup.json";

    public static string? CreateBackup(
        string documentsPath,
        Guid desktopId,
        string desktopName,
        string? realmPath,
        string? layoutPath,
        string? wallpaperPath,
        bool includeRealmFolder)
    {
        var includeFolder = includeRealmFolder &&
            !string.IsNullOrWhiteSpace(realmPath) &&
            Directory.Exists(realmPath);
        var includeLayout = !string.IsNullOrWhiteSpace(layoutPath) &&
            File.Exists(layoutPath);
        var includeWallpaper = !string.IsNullOrWhiteSpace(wallpaperPath) &&
            File.Exists(wallpaperPath);

        if (!includeFolder && !includeLayout && !includeWallpaper)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(documentsPath))
        {
            throw new InvalidOperationException(
                "Windows did not provide a Documents folder. DeskRealm will not delete desktop data without a recovery backup.");
        }

        var safeName = MakeSafeFolderName(desktopName);
        var identity = desktopId == Guid.Empty
            ? DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss-fff")
            : desktopId.ToString("N");
        var backupRoot = Path.GetFullPath(Path.Combine(
            documentsPath,
            BackupFolderName,
            safeName + "_" + identity));

        if (includeFolder && IsSameOrChildPath(backupRoot, realmPath!))
        {
            throw new InvalidOperationException(
                "The DeskRealm backup destination is inside the source desktop folder. Refusing an unsafe recursive backup.");
        }

        var manifestPath = Path.Combine(backupRoot, ManifestFileName);
        if (File.Exists(manifestPath))
        {
            var existing = ReadManifest(manifestPath);
            if (string.Equals(existing.Status, "completed", StringComparison.OrdinalIgnoreCase))
            {
                return backupRoot;
            }
        }

        Directory.CreateDirectory(backupRoot);

        var copiedFileCount = 0;
        long copiedBytes = 0;
        var folderBackupPath = Path.Combine(backupRoot, "Desktop");

        if (includeFolder)
        {
            if (Directory.Exists(folderBackupPath))
            {
                Directory.Delete(folderBackupPath, recursive: true);
            }

            CopyDirectoryContents(realmPath!, folderBackupPath);
            var sourceStats = GetDirectoryStats(realmPath!);
            var backupStats = GetDirectoryStats(folderBackupPath);
            if (sourceStats.FileCount != backupStats.FileCount ||
                sourceStats.TotalBytes != backupStats.TotalBytes)
            {
                throw new IOException(
                    $"DeskRealm backup verification failed for '{realmPath}'. " +
                    $"Source={sourceStats.FileCount} file(s)/{sourceStats.TotalBytes} byte(s); " +
                    $"backup={backupStats.FileCount} file(s)/{backupStats.TotalBytes} byte(s). " +
                    "The original desktop folder was left untouched.");
            }

            copiedFileCount += backupStats.FileCount;
            copiedBytes += backupStats.TotalBytes;
        }

        var backupLayoutPath = Path.Combine(backupRoot, "IconLayout.json");
        if (includeLayout)
        {
            CopyFileVerified(layoutPath!, backupLayoutPath);
            copiedFileCount++;
            copiedBytes += new FileInfo(backupLayoutPath).Length;
        }

        string? backupWallpaperPath = null;
        if (includeWallpaper)
        {
            var wallpaperDirectory = Path.Combine(backupRoot, "Wallpaper");
            Directory.CreateDirectory(wallpaperDirectory);
            var wallpaperFileName = Path.GetFileName(wallpaperPath) ?? "desktop-wallpaper";
            backupWallpaperPath = Path.Combine(wallpaperDirectory, wallpaperFileName);
            CopyFileVerified(wallpaperPath!, backupWallpaperPath);
            copiedFileCount++;
            copiedBytes += new FileInfo(backupWallpaperPath).Length;
        }

        var manifest = new BackupManifest
        {
            Status = "prepared",
            Product = "DeskRealm",
            SourceDesktopId = desktopId.ToString("D"),
            DesktopName = desktopName,
            OriginalRealmPath = realmPath ?? string.Empty,
            CreatedAt = DateTimeOffset.Now,
            DesktopFolderIncluded = includeFolder,
            IconLayoutIncluded = includeLayout,
            WallpaperIncluded = includeWallpaper,
            WallpaperBackupPath = backupWallpaperPath ?? string.Empty,
            FileCount = copiedFileCount,
            TotalBytes = copiedBytes,
            RealmFolderRetired = false,
            IconLayoutRetired = false
        };

        WriteManifest(manifestPath, manifest);
        return backupRoot;
    }

    public static void CompleteBackup(
        string? backupRoot,
        string? realmPath,
        string? layoutPath,
        bool retireRealmFolder)
    {
        if (string.IsNullOrWhiteSpace(backupRoot))
        {
            if (retireRealmFolder && !string.IsNullOrWhiteSpace(realmPath) && Directory.Exists(realmPath))
            {
                throw new InvalidOperationException(
                    "DeskRealm refused to remove the realm folder because no verified recovery backup exists.");
            }

            if (!string.IsNullOrWhiteSpace(layoutPath) && File.Exists(layoutPath))
            {
                throw new InvalidOperationException(
                    "DeskRealm refused to remove the icon layout because no verified recovery backup exists.");
            }

            return;
        }

        var manifestPath = Path.Combine(backupRoot, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException(
                "DeskRealm recovery manifest is missing. Original desktop data will not be deleted.",
                manifestPath);
        }

        var manifest = ReadManifest(manifestPath);
        if (string.Equals(manifest.Status, "completed", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (retireRealmFolder &&
            !string.IsNullOrWhiteSpace(realmPath) &&
            Directory.Exists(realmPath))
        {
            var backupDesktopPath = Path.Combine(backupRoot, "Desktop");
            if (!Directory.Exists(backupDesktopPath))
            {
                throw new InvalidOperationException(
                    "The recovery copy of the desktop folder is missing. The original folder was left untouched.");
            }

            Directory.Delete(realmPath, recursive: true);
            manifest.RealmFolderRetired = true;
        }

        if (!string.IsNullOrWhiteSpace(layoutPath) && File.Exists(layoutPath))
        {
            var backupLayoutPath = Path.Combine(backupRoot, "IconLayout.json");
            if (!File.Exists(backupLayoutPath))
            {
                throw new InvalidOperationException(
                    "The recovery copy of the icon layout is missing. The original layout was left untouched.");
            }

            File.Delete(layoutPath);
            manifest.IconLayoutRetired = true;
        }

        manifest.Status = "completed";
        manifest.CompletedAt = DateTimeOffset.Now;
        WriteManifest(manifestPath, manifest);
    }

    public static void DeletePreparedBackup(string? backupRoot)
    {
        if (string.IsNullOrWhiteSpace(backupRoot) || !Directory.Exists(backupRoot))
        {
            return;
        }

        var manifestPath = Path.Combine(backupRoot, ManifestFileName);
        if (File.Exists(manifestPath))
        {
            var manifest = ReadManifest(manifestPath);
            if (string.Equals(manifest.Status, "completed", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        Directory.Delete(backupRoot, recursive: true);
    }

    private static void CopyDirectoryContents(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(source))
        {
            var attributes = File.GetAttributes(file);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            var target = Path.Combine(destination, Path.GetFileName(file));
            CopyFileVerified(file, target);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            var attributes = File.GetAttributes(directory);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            var target = Path.Combine(destination, Path.GetFileName(directory));
            CopyDirectoryContents(directory, target);
        }
    }

    private static (int FileCount, long TotalBytes) GetDirectoryStats(string root)
    {
        var fileCount = 0;
        long totalBytes = 0;

        foreach (var file in Directory.EnumerateFiles(root))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            fileCount++;
            totalBytes += new FileInfo(file).Length;
        }

        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            var nested = GetDirectoryStats(directory);
            fileCount += nested.FileCount;
            totalBytes += nested.TotalBytes;
        }

        return (fileCount, totalBytes);
    }

    private static void CopyFileVerified(string source, string destination)
    {
        var parent = Path.GetDirectoryName(destination);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            Directory.CreateDirectory(parent);
        }

        File.Copy(source, destination, overwrite: true);

        var sourceInfo = new FileInfo(source);
        var destinationInfo = new FileInfo(destination);
        if (sourceInfo.Length != destinationInfo.Length)
        {
            throw new IOException(
                $"DeskRealm backup verification failed for '{source}': file sizes differ. The source was left untouched.");
        }

        using var sourceStream = File.OpenRead(source);
        using var destinationStream = File.OpenRead(destination);
        var sourceHash = SHA256.HashData(sourceStream);
        var destinationHash = SHA256.HashData(destinationStream);
        if (!CryptographicOperations.FixedTimeEquals(sourceHash, destinationHash))
        {
            throw new IOException(
                $"DeskRealm backup verification failed for '{source}': SHA-256 hashes differ. The source was left untouched.");
        }
    }

    private static bool IsSameOrChildPath(string candidate, string parent)
    {
        var fullCandidate = Path.GetFullPath(candidate)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullParent = Path.GetFullPath(parent)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return string.Equals(fullCandidate, fullParent, StringComparison.OrdinalIgnoreCase) ||
            fullCandidate.StartsWith(
                fullParent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }

    private static string MakeSafeFolderName(string name)
    {
        var source = string.IsNullOrWhiteSpace(name) ? "Desktop" : name.Trim();
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var safe = new string(source
            .Select(character => char.IsControl(character) || invalid.Contains(character) ? '_' : character)
            .ToArray())
            .Trim()
            .Trim('.', ' ');

        if (string.IsNullOrWhiteSpace(safe))
        {
            safe = "Desktop";
        }

        return safe.Length > 64 ? safe[..64].Trim().Trim('.', ' ') : safe;
    }

    private static BackupManifest ReadManifest(string path)
    {
        return JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(path))
            ?? throw new InvalidDataException($"DeskRealm recovery manifest is unreadable: {path}");
    }

    private static void WriteManifest(string path, BackupManifest manifest)
    {
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed class BackupManifest
    {
        public string Status { get; set; } = "prepared";
        public string Product { get; set; } = "DeskRealm";
        public string SourceDesktopId { get; set; } = string.Empty;
        public string DesktopName { get; set; } = string.Empty;
        public string OriginalRealmPath { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
        public bool DesktopFolderIncluded { get; set; }
        public bool IconLayoutIncluded { get; set; }
        public bool WallpaperIncluded { get; set; }
        public string WallpaperBackupPath { get; set; } = string.Empty;
        public int FileCount { get; set; }
        public long TotalBytes { get; set; }
        public bool RealmFolderRetired { get; set; }
        public bool IconLayoutRetired { get; set; }
    }
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
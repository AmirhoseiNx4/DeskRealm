namespace DeskRealm.App.Services;

internal static class AppPaths
{
    public static string AppDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DeskRealm");

    public static string LocalAppDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DeskRealm");

    // Managed virtual-desktop folders are application data, never children of the
    // user's real Desktop. Keep this location stable across upgrades and reinstalls.
    public static string RealmsRoot => Path.Combine(LocalAppDataRoot, "Realms");

    public static string ConfigPath => Path.Combine(AppDataRoot, "deskrealm.config.json");

    public static string WallpapersRoot => Path.Combine(AppDataRoot, "wallpapers");

    public static string LogDirectory => Path.Combine(LocalAppDataRoot, "logs");

    public static string LogFilePath => Path.Combine(LogDirectory, "deskrealm.log");
}

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]
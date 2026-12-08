namespace MyApp.Infrastructure;

/// <summary>
/// Per-user writable locations. Never write next to the exe (Program Files / package folder are read-only).
/// Packaged apps: Windows redirects this LocalAppData path into the package's private store
/// (removed on uninstall) — same code works in both models.
/// </summary>
internal static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyCompany", "MyApp");

    public static string LogDirectory { get; } = Path.Combine(Root, "logs");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");
}

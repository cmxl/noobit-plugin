using Microsoft.Extensions.Logging.Abstractions;
using MyApp.Core.Abstractions;
using MyApp.Core.Settings;

namespace MyApp.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("settings-tests").FullName;

    private string FilePath => Path.Combine(_dir, "settings.json");

    [Fact]
    public async Task UpdateAsync_ThenLoad_RoundTrips()
    {
        var store = new SettingsStore(FilePath, NullLogger<SettingsStore>.Instance);
        await store.UpdateAsync(s => s with { Theme = AppTheme.Dark, MainWindow = new(1, 2, 300, 400, true) }, TestContext.Current.CancellationToken);

        var reloaded = new SettingsStore(FilePath, NullLogger<SettingsStore>.Instance);
        reloaded.Load();

        Assert.Equal(AppTheme.Dark, reloaded.Current.Theme);
        Assert.Equal(new WindowPlacement(1, 2, 300, 400, true), reloaded.Current.MainWindow);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Load_CorruptFile_FallsBackToDefaults()
    {
        File.WriteAllText(FilePath, "{ not json");
        var store = new SettingsStore(FilePath, NullLogger<SettingsStore>.Instance);

        store.Load();

        Assert.Equal(AppTheme.System, store.Current.Theme);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}

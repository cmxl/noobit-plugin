using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using MyApp.Core.Abstractions;
using MyApp.Core.Settings;
using MyApp.Core.ViewModels;

namespace MyApp.Core.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("settings-vm-tests").FullName;
    private readonly IThemeService _themes = Substitute.For<IThemeService>();
    private readonly SettingsStore _store;

    public SettingsViewModelTests()
    {
        _store = new SettingsStore(Path.Combine(_dir, "settings.json"), NullLogger<SettingsStore>.Instance);
        _themes.Current.Returns(AppTheme.System);
    }

    private SettingsViewModel CreateSut() => new(_themes, _store, NullLogger<SettingsViewModel>.Instance);

    [Fact]
    public void Constructor_ShowsCurrentTheme_WithoutReapplyingIt()
    {
        _themes.Current.Returns(AppTheme.Light);

        var sut = CreateSut();

        Assert.Equal((int)AppTheme.Light, sut.SelectedThemeIndex);
        _themes.DidNotReceiveWithAnyArgs().Apply(default);
    }

    [Fact]
    public async Task SelectingDark_AppliesAndPersistsIt()
    {
        var sut = CreateSut();

        sut.SelectedThemeIndex = (int)AppTheme.Dark;
        await WaitForAsync(() => File.Exists(Path.Combine(_dir, "settings.json")));

        _themes.Received(1).Apply(AppTheme.Dark);
        var reloaded = new SettingsStore(Path.Combine(_dir, "settings.json"), NullLogger<SettingsStore>.Instance);
        reloaded.Load();
        Assert.Equal(AppTheme.Dark, reloaded.Current.Theme);
    }

    [Fact]
    public void NoSelection_IsIgnored()
    {
        var sut = CreateSut();

        sut.SelectedThemeIndex = -1;   // ComboBox reports -1 while its items are replaced

        _themes.DidNotReceiveWithAnyArgs().Apply(default);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}

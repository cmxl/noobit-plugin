using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using MyApp.Core.Abstractions;
using MyApp.Core.Settings;

namespace MyApp.Core.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeService _themes;
    private readonly SettingsStore _settings;
    private readonly ILogger<SettingsViewModel> _logger;

    public SettingsViewModel(IThemeService themes, SettingsStore settings, ILogger<SettingsViewModel> logger)
    {
        _themes = themes;
        _settings = settings;
        _logger = logger;
        SelectedThemeIndex = (int)themes.Current;
    }

    public string[] ThemeNames { get; } = ["Use system setting", "Light", "Dark"];

    [ObservableProperty]
    public partial int SelectedThemeIndex { get; set; }

    partial void OnSelectedThemeIndexChanged(int value)
    {
        if (value < 0 || (AppTheme)value == _themes.Current)
        {
            return;
        }

        var theme = (AppTheme)value;
        _themes.Apply(theme);
        _ = PersistAsync(theme);
    }

    // Fire-and-forget from a property callback: it must never throw (an escaped exception would be unobserved).
    private async Task PersistAsync(AppTheme theme)
    {
        try
        {
            await _settings.UpdateAsync(s => s with { Theme = theme });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Saving the theme failed");
        }
    }
}


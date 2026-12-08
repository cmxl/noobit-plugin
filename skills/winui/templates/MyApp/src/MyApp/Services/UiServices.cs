using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;
using MyApp.Views;
using MyApp.Core.Abstractions;
using MyApp.Core.ViewModels;

namespace MyApp.Services;

/// <summary>What UI services need from the window they serve.</summary>
public interface IWindowContext
{
    AppWindow AppWindow { get; }
    FrameworkElement RootElement { get; }   // has the XamlRoot and the effective theme
    Frame ContentFrame { get; }
}

internal sealed class DialogService(IWindowContext window) : IDialogService
{
    // WinUI allows ONE open ContentDialog per thread, across all windows:
    // a second ShowAsync throws COMException 0x80000019 "Only a single ContentDialog can be open at any time."
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<bool> ConfirmAsync(string title, string message, string primaryText, string closeText = "Cancel")
    {
        var dialog = Create(title, message, closeText);
        dialog.PrimaryButtonText = primaryText;
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public Task ShowErrorAsync(string title, string message) => ShowAsync(Create(title, message, "OK"));

    private ContentDialog Create(string title, string message, string closeText) => new()
    {
        XamlRoot = window.RootElement.XamlRoot,                    // required: no implicit window in WinUI 3
        RequestedTheme = window.RootElement.ActualTheme,           // dialogs don't inherit an in-app theme override
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        Title = title,
        Content = message,
        CloseButtonText = closeText,
        DefaultButton = ContentDialogButton.Close,
    };

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        await _gate.WaitAsync();
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            _gate.Release();
        }
    }
}

internal sealed class FilePickerService(IWindowContext window) : IFilePickerService
{
    // Windows App SDK pickers: take a WindowId (no HWND interop), work when elevated, return a path.
    public async Task<string?> PickSaveFileAsync(string suggestedName, string fileTypeLabel, string extension)
    {
        var picker = new FileSavePicker(window.AppWindow.Id) { SuggestedFileName = suggestedName };
        picker.FileTypeChoices.Add(fileTypeLabel, [extension]);
        var result = await picker.PickSaveFileAsync();
        return result?.Path;
    }
}

internal sealed class ThemeService(IWindowContext window, MyApp.Core.Settings.SettingsStore settings) : IThemeService
{
    public AppTheme Current { get; private set; } = settings.Current.Theme;

    // Application.RequestedTheme can't change at runtime (throws); set it on each window's root element.
    public void Apply(AppTheme theme)
    {
        Current = theme;
        window.RootElement.RequestedTheme = theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        window.AppWindow.TitleBar.PreferredTheme = theme switch   // caption buttons follow too
        {
            AppTheme.Light => TitleBarTheme.Light,
            AppTheme.Dark => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }
}

internal sealed class NavigationService(IWindowContext window, ILogger<NavigationService> logger) : INavigationService
{
    // Explicit ViewModel -> Page map: trim/AOT-safe, no Type.GetType(string).
    private static readonly Dictionary<Type, Type> Pages = new()
    {
        [typeof(HomeViewModel)] = typeof(HomePage),
        [typeof(SettingsViewModel)] = typeof(SettingsPage),
    };

    private Frame? _frame;

    private Frame Frame
    {
        get
        {
            if (_frame is null)
            {
                _frame = window.ContentFrame;
                _frame.Navigating += (_, _) => (CurrentViewModel as INavigationAware)?.OnNavigatedFrom();
                _frame.Navigated += OnNavigated;
            }

            return _frame;
        }
    }

    public bool CanGoBack => Frame.CanGoBack;

    public bool GoBack()
    {
        if (!Frame.CanGoBack)
        {
            return false;
        }

        Frame.GoBack();
        return true;
    }

    public bool NavigateTo<TViewModel>(object? parameter = null) where TViewModel : class
    {
        var pageType = Pages[typeof(TViewModel)];
        return Frame.CurrentSourcePageType != pageType && Frame.Navigate(pageType, parameter);
    }

    private object? CurrentViewModel => (Frame.Content as IViewFor)?.ViewModel;

    private async void OnNavigated(object sender, NavigationEventArgs e)
    {
        if (CurrentViewModel is INavigationAware aware)
        {
            try
            {
                await aware.OnNavigatedToAsync(e.Parameter);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Navigation to {Page} failed", e.SourcePageType.Name);
            }
        }
    }
}

/// <summary>Pages expose their ViewModel so navigation can call INavigationAware without DataContext.</summary>
public interface IViewFor
{
    object ViewModel { get; }
}

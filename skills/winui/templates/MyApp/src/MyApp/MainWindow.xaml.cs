using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using MyApp.Infrastructure;
using MyApp.Services;
using MyApp.Views;
using MyApp.Core.Abstractions;
using MyApp.Core.Settings;
using MyApp.Core.ViewModels;

namespace MyApp;

public sealed partial class MainWindow : Window, IWindowContext
{
    private const double MinWidthDip = 560;
    private const double MinHeightDip = 420;
    private readonly SettingsStore _settings;
    private readonly WindowPlacementTracker _placement;

    public MainWindow(SettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;          // in code: setting it in XAML is an error
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        _placement = new WindowPlacementTracker(AppWindow);
        _placement.Restore(settings.Current.MainWindow, defaultWidthDip: 1100, defaultHeightDip: 720);

        Root.Loaded += (_, _) =>
        {
            ApplyMinimumSize();
            Root.XamlRoot.Changed += (_, _) => ApplyMinimumSize();   // moved to a monitor with another scale
        };
        AppWindow.Closing += OnClosing;
    }

    public FrameworkElement RootElement => Root;

    public Frame ContentFrame => ContentFrameControl;

    // OverlappedPresenter limits are PHYSICAL pixels (verified: 800 at 150% = 533 DIP) — scale from DIPs.
    private void ApplyMinimumSize()
    {
        if (AppWindow.GetOverlappedPresenter() is { } presenter && Root.XamlRoot is { } xamlRoot)
        {
            var scale = xamlRoot.RasterizationScale;
            presenter.PreferredMinimumWidth = (int)Math.Ceiling(MinWidthDip * scale);
            presenter.PreferredMinimumHeight = (int)Math.Ceiling(MinHeightDip * scale);
        }
    }

    /// <summary>Async app shutdown (host stop, log flush) run before the window really closes.</summary>
    public Func<Task>? ShutdownAsync { get; set; }

    // Async work in Closing: cancel, finish the work, then close for real. Awaiting in Closed instead is
    // too late: once the last window is gone the dispatcher stops and continuations are dropped.
    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeConfirmed)
        {
            return;
        }

        args.Cancel = true;
        if (_closing)
        {
            return;   // second close request (double-click on X) while we are still saving
        }

        _closing = true;
        try
        {
            var placement = _placement.Capture();
            await _settings.UpdateAsync(s => s with { MainWindow = placement });
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Saving the window placement failed");
        }

        try
        {
            if (ShutdownAsync is { } shutdown)
            {
                await shutdown();
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Shutdown failed");
        }
        finally
        {
            _closeConfirmed = true;   // whatever failed above, the window must still close
            Close();
        }
    }

    private bool _closing;
    private bool _closeConfirmed;

    private void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        var navigation = App.Services.GetRequiredService<INavigationService>();
        if (args.IsSettingsInvoked)
        {
            navigation.NavigateTo<SettingsViewModel>();
        }
        else if (args.InvokedItemContainer?.Tag is "home")
        {
            navigation.NavigateTo<HomeViewModel>();
        }
    }

    private void OnFrameNavigated(object sender, NavigationEventArgs e)
    {
        AppTitleBar.IsBackButtonEnabled = ContentFrameControl.CanGoBack;
        NavView.SelectedItem = e.SourcePageType == typeof(SettingsPage)
            ? NavView.SettingsItem
            : NavView.MenuItems[0];
    }

    private void OnBackRequested(TitleBar sender, object args) =>
        App.Services.GetRequiredService<INavigationService>().GoBack();

    private void OnPaneToggleRequested(TitleBar sender, object args) => NavView.IsPaneOpen = !NavView.IsPaneOpen;
}



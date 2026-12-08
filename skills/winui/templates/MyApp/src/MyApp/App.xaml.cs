using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using MyApp.Infrastructure;
using MyApp.Services;
using MyApp.Views;
using MyApp.Core.Abstractions;
using MyApp.Core.Settings;
using MyApp.Core.ViewModels;
using Serilog;

namespace MyApp;

public partial class App : Application
{
    private readonly IHost _host;
    private MainWindow? _mainWindow;
    private bool _launched;

    public App()
    {
        // 1. Logging first, so even host construction failures are recorded.
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.File(Path.Combine(AppPaths.LogDirectory, "app-.log"),
                rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14,
                flushToDiskInterval: TimeSpan.FromSeconds(2))
            .CreateLogger();

        // 2. Crash guards — all four, before anything can throw.
        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception on a background thread (terminating: {Terminating})", e.IsTerminating);
            Log.CloseAndFlush();
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };
        SynchronizationContext.SetSynchronizationContext(
            new ExceptionRoutingSynchronizationContext(DispatcherQueue.GetForCurrentThread()));

        InitializeComponent();

        // 3. Generic Host: DI, configuration, logging. Never host.Run() — WinUI owns the message loop.
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Services.AddSerilog();   // uses Log.Logger from above

        builder.Services.AddSingleton(sp => new SettingsStore(AppPaths.SettingsFile, sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SettingsStore>>()));
        builder.Services.AddSingleton<IItemSource, DemoItemSource>();

        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddSingleton<IWindowContext>(sp => sp.GetRequiredService<MainWindow>());
        builder.Services.AddSingleton<INavigationService, NavigationService>();
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<IFilePickerService, FilePickerService>();
        builder.Services.AddSingleton<IThemeService, ThemeService>();

        builder.Services.AddTransient<HomeViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        _host = builder.Build();
    }

    public static IServiceProvider Services => ((App)Current)._host.Services;

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Log.Information("Starting {Version}", typeof(App).Assembly.GetName().Version);
            var settings = _host.Services.GetRequiredService<SettingsStore>();
            settings.Load();

            _mainWindow = _host.Services.GetRequiredService<MainWindow>();
            _host.Services.GetRequiredService<IThemeService>().Apply(settings.Current.Theme);   // before first frame
            _mainWindow.ShutdownAsync = async () =>   // runs in Closing, before the dispatcher stops
            {
                await _host.StopAsync(TimeSpan.FromSeconds(5));
                _host.Dispose();
                await Log.CloseAndFlushAsync();
            };
            _mainWindow.Activate();   // first frame as early as possible
            _launched = true;

            await _host.StartAsync();
            _host.Services.GetRequiredService<INavigationService>().NavigateTo<HomeViewModel>();

            if (Environment.GetCommandLineArgs().Contains("--selftest-crash"))
            {
                SelfTestCrash();   // tools/Test-AppSmoke.ps1 asserts the app survives and logs it
            }
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Startup failed");
            await Log.CloseAndFlushAsync();
            Exit();
        }
    }

    // Regression guard for the crash-routing context: without it this kills the process (0xC000027B).
    private static async void SelfTestCrash()
    {
        await Task.Yield();
        throw new InvalidOperationException("Self-test: exception escaping an async void method");
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.Exception, "Unhandled UI exception: {Message}", e.Message);
        if (!_launched)
        {
            // Startup is broken. Handled=false does NOT reliably end the process (measured), so end it.
            Log.CloseAndFlush();
            Exit();
            return;
        }

        // Keep running: tell the user instead of vanishing. Writes are atomic, so state on disk stays valid.
        e.Handled = true;
        var message = e.Message;   // event args are not valid after the handler returns
        _mainWindow?.DispatcherQueue.TryEnqueueSafe(() =>
            _ = _host.Services.GetRequiredService<IDialogService>()
                .ShowErrorAsync("Something went wrong", $"{message}\n\nDetails are in the log: {AppPaths.LogDirectory}"));
    }
}

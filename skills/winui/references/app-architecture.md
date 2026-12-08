# App architecture

The template ([../templates/MyApp](../templates/MyApp)) implements §1–§8 and is the source of truth; the
snippets here explain it. §9–§13 cover what the template doesn't include.

## 1. Layers

| Layer | Project | May reference | Never |
|---|---|---|---|
| Views (XAML + thin code-behind), `MainWindow`, UI services (`DialogService`, `FilePickerService`, `NavigationService`, `ThemeService`) | `MyApp` (WinUI) | Core, Windows App SDK | business logic |
| ViewModels, UI abstractions, settings, domain services | `MyApp.Core` (`net10.0`) | MVVM Toolkit, `Microsoft.Extensions.*.Abstractions` | `Microsoft.UI.*`, `Windows.*`, `Window`, `XamlRoot`, `DispatcherQueue`, `ContentDialog`, `StorageFile`, `ResourceLoader` |
| Data/HTTP (optional) | `MyApp.Infrastructure` (`net10.0`) | EF Core 10, `IHttpClientFactory` | UI types |

DI lifetimes:

- **Singleton**: window, navigation, dialogs, settings store, caches.
- **Transient**: ViewModels, so each navigation gets a fresh instance.
- **Scoped**: one scope per extra window in multi-window apps (§10).

Pages are created by `Frame` with their parameterless constructor, so a page resolves its ViewModel from
`App.Services`. This is the only place a service locator is allowed:

```csharp
public sealed partial class HomePage : Page, IViewFor
{
    public HomePage()
    {
        ViewModel = App.Services.GetRequiredService<HomeViewModel>();
        InitializeComponent();
    }
    public HomeViewModel ViewModel { get; }
    object IViewFor.ViewModel => ViewModel;
}
```

## 2. Startup (`App.xaml.cs`) — order matters

1. **Serilog `Log.Logger` first**, writing a file sink to `%LocalAppData%\<Company>\<App>\logs\app-.log`
   (daily, 14 files, `flushToDiskInterval` 2 s). Host construction failures are then logged too.
2. **The four crash guards** (SKILL.md rule 2), before `InitializeComponent()`.
3. **`Host.CreateApplicationBuilder`** (`ContentRootPath = AppContext.BaseDirectory` if you ship
   `appsettings.json` as `Content`). `Services.AddSerilog()` with no arguments reuses `Log.Logger`.
4. **`OnLaunched`** (`async void`, so the body is wrapped in try/catch):
   1. Load settings.
   2. Resolve `MainWindow`, apply the saved theme **before** `Activate()` (no flash).
   3. `Activate()` as early as possible.
   4. `await _host.StartAsync()` (runs `IHostedService`s).
   5. Navigate to the first page.
   6. On failure: log Fatal, flush, `Exit()`.
5. **Shutdown runs in the main window's `Closing`**, not `Closed`. `MainWindow.ShutdownAsync` (set by
   `App`) does `await _host.StopAsync(5 s)`, dispose and `await Log.CloseAndFlushAsync()` inside the
   cancel → await → `Close()` sequence. After `Closed` of the last window the dispatcher stops, and
   awaited continuations are silently dropped (hosted services not stopped, last log lines lost).

The crash-routing context in full ([template](../templates/MyApp/src/MyApp/Infrastructure/ExceptionRoutingSynchronizationContext.cs)):

```csharp
internal sealed class ExceptionRoutingSynchronizationContext(DispatcherQueue queue) : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        _ = queue.TryEnqueue(() => Invoke(d, state));   // false only while the queue shuts down
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (!queue.HasThreadAccess) throw new NotSupportedException("Send is not supported across threads; use Post.");
        d(state);   // synchronous caller: its exception propagates to it
    }

    public override SynchronizationContext CreateCopy() => new ExceptionRoutingSynchronizationContext(queue);

    private static void Invoke(SendOrPostCallback d, object? state)
    {
        try { d(state); }
        catch (Exception ex) { WinRT.ExceptionHelpers.ReportUnhandledError(ex); }   // → Application.UnhandledException
    }
}
```

Behaviour measured on 2.7.0 (Debug, trimmed and AOT builds):

| Exception source | Default WinUI | With the routing context |
|---|---|---|
| Sync XAML event handler | `Application.UnhandledException` | same |
| `async void` method / async event handler / `[RelayCommand]` async method | **process dies 0xC000027B, no handler** | `Application.UnhandledException`, app keeps running if `Handled = true` |
| `DispatcherQueue.TryEnqueue` callback | **dies 0xC000027B** | **still dies**: use `TryEnqueueSafe` |
| Unobserved faulted `Task` | `TaskScheduler.UnobservedTaskException` (on GC) | same |

`Handled = false` after `ReportUnhandledError` did **not** end the process in the test. If an error must be
fatal, log, flush and call `Environment.FailFast`/`Exit()` yourself. The template does this for
exceptions before launch completes.

Known exceptions are still handled where they occur: the ViewModel catches `IOException`,
`HttpRequestException`, `UnauthorizedAccessException` and shows them (InfoBar/dialog). The global handler
is the safety net, not the error UX.

## 3. ViewModels (CommunityToolkit.Mvvm 8.4.2)

```csharp
public sealed partial class HomeViewModel(IItemSource source, IDialogService dialogs,
    IFilePickerService picker, ILogger<HomeViewModel> logger) : ObservableObject, INavigationAware
{
    public ObservableCollection<string> Items { get; } = [];      // concrete type; registered for CsWinRT (rule 4)

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool IsLoaded { get; set; }                     // partial PROPERTY, not field (MVVMTK0045)

    [RelayCommand(IncludeCancelCommand = true)]                    // LoadCommand + LoadCancelCommand
    private async Task LoadAsync(CancellationToken ct) { … }      // continuations resume on the UI thread

    [RelayCommand(CanExecute = nameof(IsLoaded))]
    private async Task ExportAsync(CancellationToken ct) { … }

    public Task OnNavigatedToAsync(object? parameter) => LoadCommand.ExecuteAsync(null);
    public void OnNavigatedFrom() => LoadCommand.Cancel();         // leaving the page cancels the load
}
```

- `AsyncRelayCommand` disables itself while running (`AllowConcurrentExecutions = false`, the default):
  built-in double-click protection. Bind progress to `LoadCommand.IsRunning`.
- `ExecuteAsync` **ignores `CanExecute`**. When code calls it directly, guard inside the method.
- Async command exceptions are rethrown into the `async void` path, i.e. the crash path of rule 2. Catch
  the expected ones in the method.
- `On<Prop>Changed` partial methods also fire for the initial assignment in the constructor. Compare
  with the current state before acting (see `SettingsViewModel`).
- Messages between ViewModels: inject `IMessenger` (`WeakReferenceMessenger`) rather than using
  `.Default` statics; a `StrongReferenceMessenger` needs explicit unregistering.
- Validation: `ObservableValidator` works, but WinUI controls show no built-in error visuals. Bind an
  error text/InfoBar yourself.

## 4. Binding rules

- `{x:Bind ViewModel.X, Mode=OneWay}` for anything that changes; `TwoWay` for input. `TextBox.Text`
  TwoWay updates on LostFocus; add `UpdateSourceTrigger=PropertyChanged` for live validation.
- Function bindings and `x:Bind` to commands work (`Command="{x:Bind ViewModel.LoadCommand}"`). To show
  something derived (`HasError`), prefer a computed property with `[NotifyPropertyChangedFor]` over
  converters.
- `DataTemplate x:DataType="local:Item"` (or `x:String`); `{x:Bind}` inside a template binds to the item.
- `x:Bind` function bindings call **instance** methods of the page; a `static` page method makes the
  generated `*.g.cs` fail with CS0176.
- `ListView.SelectedItem` is `object`: bind it `Mode=OneWay` from a typed ViewModel property and push
  the selection back in a `SelectionChanged` handler (or bind `SelectedIndex`), instead of a TwoWay
  binding that needs a converter.
- `<Image Source="" />` fail-fasts at startup. Set `Source` only when you have a valid URI.
- `Window` is not a `FrameworkElement`: no `Resources`, `DataContext`, `Loaded`, `RequestedTheme` or
  VisualStateManager. Put them on the root `Grid` (`x:Name="Root"`).

## 5. Navigation shell

`MainWindow.xaml`: a `TitleBar` (Windows App SDK control, drag regions automatic since 2.1.3) in row 0,
and a `NavigationView` with `IsBackButtonVisible="Collapsed"` and `IsPaneToggleButtonVisible="False"`
wrapping a `Frame` in row 1. TitleBar `BackRequested` → `navigation.GoBack()`, `PaneToggleRequested` →
`NavView.IsPaneOpen = !NavView.IsPaneOpen`, `IsBackButtonEnabled="{x:Bind ContentFrameControl.CanGoBack,
Mode=OneWay}"`. In code:

```csharp
ExtendsContentIntoTitleBar = true;          // in XAML this is an error
SetTitleBar(AppTitleBar);
AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
```

`NavigationService` keeps a `Dictionary<Type, Type>` VM→Page map, which is trim-safe; avoid
`Type.GetType(string)` from Tag values. It calls `INavigationAware.OnNavigatedFrom` on `Frame.Navigating`
and `OnNavigatedToAsync` (try/catch + log) on `Frame.Navigated`. Handle `ItemInvoked` (not
`SelectionChanged`) and sync `NavView.SelectedItem` in `Frame.Navigated`, so back navigation highlights
the right item. Keep navigation parameters primitive (ids), because the back stack holds them.

## 6. Dialogs, pickers, threading

- `DialogService`: `XamlRoot` from the window root, `RequestedTheme = root.ActualTheme`,
  `Style = DefaultContentDialogStyle`, `DefaultButton = Close` for destructive confirmations, a
  `SemaphoreSlim(1,1)` around `ShowAsync`, and a new instance per call.
- `FilePickerService`: `new FileSavePicker(appWindow.Id) { SuggestedFileName = … }`,
  `FileTypeChoices.Add("Text file", [".txt"])`, `(await picker.PickSaveFileAsync())?.Path`. The Core
  layer gets a `string?` path, never a `StorageFile`. Windows App SDK 2.0 added `SuggestedStartFolder`,
  `SettingsIdentifier`, `Title` and `PickMultipleFoldersAsync`.
- UWP-era APIs that need an owner window (`MessageDialog`, `DataTransferManager`, Store purchase UI):
  `WinRT.Interop.InitializeWithWindow.Initialize(obj, WindowNative.GetWindowHandle(window))`. Prefer
  the WinUI/Windows App SDK replacement.
- Threading: mutate collections after `await`, not inside `Task.Run`. A background source (timer,
  socket, messenger from a hosted service) marshals with `window.DispatcherQueue.TryEnqueueSafe(…)`.
  `DispatcherQueue.TryEnqueue` returns `bool` and can't be awaited. For an awaitable version use
  `CommunityToolkit.WinUI`'s `EnqueueAsync` or a `TaskCompletionSource` wrapper. Callbacks that arrive
  off-thread: `AppInstance.Activated`, `AppNotificationManager.NotificationInvoked`.

## 7. Window size, placement, closing

The template's `MainWindow` + `WindowPlacementTracker` + `AppWindowExtensions`:

- **First start**: size in DIPs × `GetDpiForWindow(hwnd)/96`, centred on the work area.
- **Minimum size**: `PreferredMinimumWidth/Height = ceil(dip × XamlRoot.RasterizationScale)` in
  `Root.Loaded`, recomputed on `XamlRoot.Changed`. It clamps programmatic and user resizing.
- **Placement**: track `AppWindow.Changed` (position/size) only while the presenter state is
  `Restored`, so the restored bounds survive maximize. On close, save `X, Y, Width, Height,
  IsMaximized`. On start, clamp into `DisplayArea.GetFromRect(rect, DisplayAreaFallback.Nearest).WorkArea`,
  `MoveAndResize`, then `Maximize()` if saved maximized. Verified in all three build modes, including
  maximize → close → reopen → restore.
- **Presenter access**: always `AppWindow.GetOverlappedPresenter()` (`Kind` check + `As<T>()`), never `is`.
- **Closing with async work**: cancel → set a `_closing` flag (a second close request while saving
  only cancels) → await → in `finally` set `_closeConfirmed` and `Close()`. Catch everything there:
  an exception must never leave a window that can't be closed.
- **Icon**: `<ApplicationIcon>Assets\AppIcon.ico</ApplicationIcon>` for the exe plus
  `AppWindow.SetIcon("Assets/AppIcon.ico")` for the title bar/taskbar (unpackaged); set
  `<Version>`/`<Product>`/`<Company>` in the csproj for file properties.
- Window flicker during resize (microsoft-ui-xaml #5148) is open in 2.7. Keep the root background on
  the theme/Mica so it shows less, and do no heavy work in `SizeChanged`.

## 8. Theme, backdrop, settings

- Theme: `root.RequestedTheme = Light/Dark/Default` for each window, plus
  `AppWindow.TitleBar.PreferredTheme = Light/Dark/UseDefaultAppMode`. Persist the choice and apply it
  before the first `Activate()`. High contrast overrides `RequestedTheme`; use `{ThemeResource}`
  brushes and add `HighContrast` theme dictionaries for custom colors.
- Mica: `<Window.SystemBackdrop><MicaBackdrop /></Window.SystemBackdrop>`; it falls back to a solid
  color on Windows 10. Page/Grid backgrounds stay transparent where Mica should show. Don't opt into
  the "System Composition Engine": backdrops are unsupported there (2.6.5).
- Settings: one versioned `AppSettings` record, System.Text.Json **source-generated** context, atomic
  write, defaults on a corrupt file (template `SettingsStore`, unit-tested). Roaming settings are
  deprecated on Windows 11.

## 9. Data, HTTP, secrets

- SQLite: `AddDbContextFactory<AppDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(AppPaths.Root,
  "app.db")}"))`, `await using var db = await factory.CreateDbContextAsync(ct)` per operation. Run
  migrations at startup after the window shows, with a progress state (`noobit:data-access`,
  `noobit:sqlite`). EF Core **10.0.x** on .NET 10.
- HTTP: `AddHttpClient<IApiClient, ApiClient>(c => c.BaseAddress = …).AddStandardResilienceHandler()`;
  disable retries for non-idempotent calls (`Retry.DisableForUnsafeHttpMethods()`). Pass the
  command's `CancellationToken`.
- Secrets/tokens: `ProtectedData.Protect(bytes, entropy, DataProtectionScope.CurrentUser)` (NuGet
  `System.Security.Cryptography.ProtectedData`), or `Windows.Security.Credentials.PasswordVault`
  (passwords only, max 20 per app). Never in `appsettings.json`, settings files or logs.
- Sign-in to Entra/Microsoft accounts: MSAL.NET with the WAM broker (needs the window handle).

## 10. Multiple windows

All windows share **one UI thread**: one ContentDialog at a time across all of them, and one blocked
handler freezes every window.

- Track windows in `Dictionary<WindowId, Window>`; remove them in `Closed`.
- Create an `IServiceScope` per secondary window. Its `DialogService`, `NavigationService` and
  `IWindowContext` are **Scoped** and bound to that window. Dispose the scope in `Closed`.
- The main window closing ends the app (`DispatcherShutdownMode.OnLastWindowClose` when it's the last).
  Tray-style apps: `Application.Current.DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown`,
  intercept `AppWindow.Closing` (`Cancel = true; sender.Hide()`), exit with `Application.Current.Exit()`.
  There is no built-in tray icon: use `H.NotifyIcon.WinUI` or `Shell_NotifyIcon` interop.
- Leaks (open in 2.7): a closed window whose content is a `Page` and whose `XamlRoot` was used leaks
  (#12833). For windows opened and closed repeatedly, reuse them (`Hide`/`Show`), use a `UserControl`
  as root, and set `Content = null` on close. Keep `x:Bind` out of `Window` XAML itself (#7282): host a
  page/user control.
- A page's window: `XamlRoot.ContentIslandEnvironment.AppWindowId` in `Loaded` (`XamlRoot` is null in
  the constructor).

## 11. Single instance (from Microsoft's docs, not verified here)

Needs a custom `Main`. Add `<DefineConstants>$(DefineConstants);DISABLE_XAML_GENERATED_MAIN</DefineConstants>`;
since 2.3.1 the generated Main is renamed to `XamlGeneratedProgram.XamlGeneratedMain()` instead of removed.

```csharp
public static class Program
{
    [STAThread]
    private static int Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        var key = AppInstance.FindOrRegisterForKey("MyCompany.MyApp");
        if (!key.IsCurrent)
        {
            // Redirect on a worker thread and wait without blocking the STA (CoWaitForMultipleObjects),
            // then SetForegroundWindow — full helper: learn.microsoft.com …/applifecycle-single-instance
            RedirectActivationTo(AppInstance.GetCurrent().GetActivatedEventArgs(), key);
            return 0;
        }
        key.Activated += OnActivated;   // background thread: marshal to the UI, then window.Activate()
        Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();              // App's constructor still installs the routing context
        });
        return 0;
    }
}
```

`RedirectActivationToAsync(...).GetAwaiter().GetResult()` on the main STA thread hangs; use the documented helper.

## 12. Localization, accessibility

- Strings in `Strings/<lang>/Resources.resw`. XAML uses `x:Uid="Save"` → keys `Save.Content` (for a
  Button; `Save.Text` on a Button is a runtime error). In code use
  `new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader().GetString("Save/Content")`, with
  dots becoming `/`. Keep `ResourceLoader` behind an `ILocalizer` in the Core layer.
- Unpackaged apps resolve resources by the **system display language**, not the user's preferred list.
  A runtime language switch doesn't refresh loaded `x:Uid` UI: persist the choice and restart or
  recreate the frame.
- `KeyboardAccelerators` fire for the whole window: a shortcut can start a second dialog flow while one
  is running (the dialog gate would queue it). Bind such commands' `CanExecute` to an `IsBusy` flag.
- `KeyboardAccelerators` fire for the whole window: a shortcut can start a second dialog flow while one
  is running (the dialog gate only queues it). Gate such commands with an `IsBusy` flag in `CanExecute`.
- Every interactive control gets `AutomationProperties.Name` (if it has no visible text) and
  `AutomationProperties.AutomationId` (stable id for tests). Keyboard: everything reachable by Tab,
  `KeyboardAccelerators` on the root element, visible focus. Test contrast themes and 200 % text.

## 13. Performance

- Startup: constructor does only crash guards, logging and DI; `OnLaunched` shows the window first, then
  starts the host and loads data with a progress state.
- Virtualize lists (rule 15). Use `x:Load="False"` for rarely shown UI (better than `Collapsed`),
  `x:Phase` for heavy item templates, and lean templates.
- No `{Binding}`, and no `x:Name` on resources (defeats lazy creation). Page-only resources go in the
  page, not `App.xaml`.
- Measure Release builds on real hardware; WPR's XAML profile + WPA for frame analysis.
- 2.3.1 added opt-in XAML performance changes (`DefaultStyleOptimizations`, `OptimizeApplyStyles`, …).
  2.7.0 still fixed bugs in them: enable only with tests.

---
name: winui
description: 'Use when building or fixing a WinUI 3 / Windows App SDK desktop app in C# — new app setup, XAML and x:Bind, MVVM Toolkit, DI/Generic Host, NavigationView/TitleBar, ContentDialog, file pickers, window size/placement, theming, MSIX or unpackaged deployment, trimming/Native AOT, tests — or symptoms like the app silently vanishing (0xC000027B), "Class not registered", RPC_E_WRONG_THREAD, Release-only crashes. Not for WPF, WinForms, .NET MAUI or UWP.'
---

# WinUI 3 desktop apps (Windows App SDK 2.x, .NET 10)

## Overview

A WinUI app here is a **thin WinUI project** (views, window, platform services) on top of a **plain
`net10.0` Core library** (ViewModels with CommunityToolkit.Mvvm, service interfaces, settings) that is
unit-tested with xUnit v3 on any machine. The Generic Host provides DI, configuration and Serilog. Four
crash guards are installed before anything else, because WinUI's defaults let many exceptions kill the
process **without any handler running**.

The template in [templates/MyApp](templates/MyApp) was verified live in December 2026 on Windows 11
(150 % scaling) against **Windows App SDK 2.7.0**, .NET SDK 10.0.404 and CsWinRT 2.x. It was built and
driven by UI Automation in all three build modes: Debug (JIT), Release trimmed + ReadyToRun, and Native
AOT. Each rule below marked *(verified)* was reproduced there; the others come from Microsoft's docs and
release notes. Where a detail is missing or doubtful, check the official docs (bottom) instead of guessing.

Version facts that change what you write:

- **Windows App SDK 2.x is current** (SemVer since 2.0, April 2026; latest 2.7.0, servicing until
  2027-04-29). **1.8 left servicing on 2026-09-24**: don't start on it, migrate off it. Support requires
  the latest patch, and many crash fixes only exist in late 2.x patches.
- `Microsoft.WindowsAppSDK` is a metapackage (component packages `.WinUI`, `.Foundation`, …); keep every
  `Microsoft.WindowsAppSDK.*` at the same version.
- Template Studio is dead (last real update Nov 2023). Microsoft's successor is the preview
  `dotnet new winui*` pack (`Microsoft.WindowsAppSDK.WinUI.CSharp.Templates`, 0.0.8-alpha) and the
  `winapp` CLI. Use this skill's template instead: it adds the crash guards, DI and tests theirs lack.
- WinAppDriver and the Appium Windows driver are unmaintained/archived; see testing.md for what replaced them.

## When to use

- Starting a WinUI desktop app, or adding pages, windows, dialogs, settings, file access, theming.
- Reviewing or fixing WinUI code: threading, bindings, crashes, memory, startup, packaging.
- Symptoms: app vanishes with no log (Event Viewer: `0xc000027b`, faulting module `CoreMessagingXP.dll` or
  `Microsoft.UI.Xaml.dll`), works in Debug but not in the published build, `Class not registered
  (0x80040154)`, `0x80073D54 The process has no package identity`, `RPC_E_WRONG_THREAD 0x8001010E`,
  "This element does not have a XamlRoot", "Only a single ContentDialog can be open at any time", UI that
  never updates, a window that can be shrunk to nothing.

Out of scope: WPF, WinForms, .NET MAUI (it hosts WinUI but has its own rules), UWP, C++/WinRT apps, and
the backend the app talks to (`noobit:aspnet-backend`).

## Reference files — read the one you need

| File | Read when |
|---|---|
| [templates/MyApp](templates/MyApp) | **Starting an app**: copy the folder, replace `MyApp`/`MyCompany`, regenerate lock files. Compiles warning-free, 10 passing tests, smoke test included |
| [references/project-setup.md](references/project-setup.md) | csproj properties, packaged vs unpackaged, run/build/publish commands, trimming & AOT, MSIX, signing, distribution, CI, build/deploy error table |
| [references/app-architecture.md](references/app-architecture.md) | App startup (host, Serilog, crash guards), MVVM, navigation, dialogs, pickers, threading, windows (size, placement, title bar, Mica, multi-window, single instance), theme, settings, secrets, localization, performance |
| [references/known-issues.md](references/known-issues.md) | A WinUI behaviour looks like a bug: symptom → cause → status in 2.7.0 → fix, for ~50 known caveats |
| [references/testing.md](references/testing.md) | ViewModel/service tests, UI-thread tests, UI automation smoke tests, CI |

## Core rules

1. **Pin the latest Windows App SDK 2.x patch** (`2.7.0`) and `Microsoft.Windows.SDK.BuildTools`
   (`10.0.28000.3231`) in `Directory.Packages.props`. TFM `net10.0-windows10.0.26100.0`,
   `TargetPlatformMinVersion` `10.0.17763.0`, platforms x64/ARM64 (**never AnyCPU**). Also pin
   `WindowsSdkPackageVersion` `10.0.26100.87`: unpinned, a RID-specific restore picked an old projection
   pack whose trim warnings broke the publish *(verified)*. Bump each of them on purpose and re-run the
   smoke test. Never `dotnet build -o`: the redirected output dies with `XamlParseException`
   *(verified)*.
2. **Install all four crash guards in the `App` constructor, before `InitializeComponent()`**
   *(verified)*. Without the third one, any exception escaping an `async void` method (async event
   handlers, every `[RelayCommand]` async method, `async void OnLaunched`) **terminates the process
   with 0xC000027B, and neither `Application.UnhandledException` nor `AppDomain.UnhandledException`
   runs**: no log, no dialog.
   1. `Application.UnhandledException`: log Fatal, set `Handled = true` once the window is up, and tell
      the user. Before launch completes, flush the log and `Exit()` yourself: `Handled = false` did
      not end the process *(verified)*.
   2. `AppDomain.CurrentDomain.UnhandledException`: log Fatal and flush (background threads; the process
      ends).
   3. `SynchronizationContext.SetSynchronizationContext(new ExceptionRoutingSynchronizationContext(
      DispatcherQueue.GetForCurrentThread()))` routes UI-thread continuation exceptions to (1).
      It is our own class, not a framework type, so include it whenever you give a user code (they
      don't have the plugin's template). Full version with the `Send` guard and measured behaviour:
      [references/app-architecture.md](references/app-architecture.md).

      ```csharp
      internal sealed class ExceptionRoutingSynchronizationContext(DispatcherQueue queue) : SynchronizationContext
      {
          public override void Post(SendOrPostCallback d, object? state) =>
              _ = queue.TryEnqueue(() =>
              {
                  try { d(state); }
                  catch (Exception ex) { WinRT.ExceptionHelpers.ReportUnhandledError(ex); }   // → Application.UnhandledException
              });
          public override SynchronizationContext CreateCopy() => new ExceptionRoutingSynchronizationContext(queue);
      }
      ```
   4. `TaskScheduler.UnobservedTaskException`: log and `SetObserved()`.

   `DispatcherQueue.TryEnqueue` callbacks bypass all four and still fail fast *(verified)*. Use
   `TryEnqueueSafe` from the template, or catch inside the callback.
3. **ViewModels live in a `net10.0` library with no WinUI or `Windows.*` types.** They get UI
   capabilities only through interfaces (`IDialogService`, `IFilePickerService`, `INavigationService`,
   `IThemeService`) implemented in the WinUI project. MVVM Toolkit 8.4.2 with **partial properties**
   (`[ObservableProperty] public partial string Name { get; set; }`). Fields trigger MVVMTK0045 and
   aren't AOT-safe. No `LangVersion` change is needed on .NET 10.
4. **Collections and arrays that cross into XAML from the Core library need
   `[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(ObservableCollection<T>))]`** (and
   `typeof(T[])` for arrays) in the WinUI project, plus `AllowUnsafeBlocks` *(verified)*. CsWinRT never
   sees those types, so a trimmed or AOT build throws `NullReferenceException` in
   `WinRT.TypeExtensions.GetAbiToProjectionVftblPtr` (trimmed) or `E_INVALIDARG 0x80070057` (AOT) at
   `ItemsSource`, while Debug works. Expose concrete types (`ObservableCollection<T>`, `T[]`), never
   `IReadOnlyList<T>` filled by a collection expression. The element type (a Core record shown in the
   list) did not need registering for the trimmed build *(verified)*. Under AOT that is unverified, so
   registering it too is harmless.
5. **`{x:Bind}` only, always with an explicit mode for changing data (`Mode=OneWay`/`TwoWay`).**
   `x:Bind` defaults to **OneTime** *(verified: the UI never updates)*. It binds to the page's
   `ViewModel` property, not `DataContext`. `{Binding}` is reflection-based and breaks under trimming.
   `DataTemplate`s need `x:DataType`.
6. **Never test a WinRT object's runtime type with `is`/`as`.** `AppWindow.Presenter is
   OverlappedPresenter` is **always false under Native AOT** *(verified)*, which silently disables min
   size, maximize and placement code. Check `Presenter.Kind`, then `presenter.As<OverlappedPresenter>()`
   (the template's `GetOverlappedPresenter()`).
7. **UI objects only on the UI thread.** Touching them, or a bound `ObservableCollection`, from a
   background thread throws `RPC_E_WRONG_THREAD 0x8001010E` *(verified)*. `await` I/O from the
   ViewModel (continuations return to the UI thread), push only CPU work to `Task.Run` and return the
   result. `Window.Dispatcher` is always `null`; use `DispatcherQueue`. `DispatcherQueue.GetForCurrentThread()`
   is `null` on worker threads *(verified)*.
8. **Dialogs go through one `DialogService`** that sets `XamlRoot` (otherwise `ArgumentException`
   "This element does not have a XamlRoot") and copies `RequestedTheme` from the root element (dialogs
   ignore an in-app theme override). It also serializes with a `SemaphoreSlim`: a second `ShowAsync`
   throws `COMException 0x80000019` "Only a single ContentDialog can be open at any time", even across
   windows. All three are *(verified)*. Create a new `ContentDialog` per show.
9. **Pickers are `Microsoft.Windows.Storage.Pickers`** (`new FileSavePicker(appWindow.Id)`). They take a
   `WindowId`, work elevated and return a path (`null` = cancelled). Use `Windows.Storage.Pickers` only
   with `InitializeWithWindow`, and never in new code.
10. **Window sizes are physical pixels.** `OverlappedPresenter.PreferredMinimumWidth/Height` clamps
    both `Resize` and user dragging; multiply DIPs by `XamlRoot.RasterizationScale` and recompute on
    `XamlRoot.Changed` *(verified: 560×420 DIP → 840×630 px at 150 %)*. Don't subclass the WndProc for
    `WM_GETMINMAXINFO`. Persist the restored bounds plus a maximized flag yourself, clamp them into
    `DisplayArea.GetFromRect(…, Nearest).WorkArea` on start *(verified)*. The placement-persistence
    APIs are experimental in 2.7 and must not ship.
11. **Async work in `AppWindow.Closing`: set `args.Cancel = true`, await it, then `Close()` again**
    (re-entrancy flag, `Close()` in `finally`). This includes app shutdown (host `StopAsync`, log
    flush): after the last window's `Closed` the dispatcher stops and awaited continuations are dropped. Write files
    atomically (temp file + `File.Move(…, overwrite: true)`).
12. **Per-user data under `%LocalAppData%\<Company>\<App>`** (settings JSON via System.Text.Json source
    generation, logs, SQLite). Never next to the exe. In packaged apps Windows redirects that path into
    the package. Never `Windows.Storage.ApplicationData.Current` in code that can run unpackaged: it
    throws `0x80073D54` *(verified)*. `Microsoft.Windows.Storage.ApplicationData.GetForUnpackaged(…)`
    works there *(verified)*.
13. **Runtime theme switches set `RequestedTheme` on each window's root element** plus
    `AppWindow.TitleBar.PreferredTheme`. `Application.RequestedTheme` can't change at runtime. Brushes use
    `{ThemeResource}`.
14. **Shell = `TitleBar` control above a `NavigationView`** (`ExtendsContentIntoTitleBar = true;
    SetTitleBar(…)` **in code**, not XAML). NavigationView's own back/pane buttons are hidden. Mica via
    `Window.SystemBackdrop`. Navigation is ViewModel-first through an explicit VM→Page map (trim-safe),
    with `INavigationAware` cancelling work in `OnNavigatedFrom`.
15. **Lists must virtualize:** `ListView`/`ItemsView` in a star-sized Grid row, never inside a
    `StackPanel` or `ScrollViewer` *(verified: 72 of 500 items realized)*.
16. **Never run the UI elevated** (`asInvoker`): elevated WinUI loses drag & drop, app notifications,
    old pickers and Hot Reload. Split admin work into a separate process.
17. **Test the published build, not only F5.** Every release runs the template's
    `tools/Test-AppSmoke.ps1` (UI Automation, extended per app) against the `dotnet publish` output in
    the mode you ship (trimmed and/or AOT). Among other checks, it starts the app with `--selftest-crash`
    to prove rule 2 still holds.
18. **Deployment default: unpackaged + self-contained** (`WindowsPackageType=None`,
    `WindowsAppSDKSelfContained` + `SelfContained`). It runs without Developer Mode, a certificate or an
    installed runtime, and is xcopy/installer friendly (~150 MB trimmed). Choose **MSIX** when you need
    package identity (Store, App Installer auto-update, background tasks, share target, startup task,
    file/protocol associations via the manifest). project-setup.md has the decision table and the switch.

## Stack fit (deliberate deviations)

- **Web-only rules don't apply** (per CLAUDE.md "other app shapes"): no cookie BFF, nginx, Docker or
  output caching. When the app calls the team's API it is **not a browser client**: use token-based
  auth (MSAL with the WAM broker for Entra accounts, or the API's own token/API-key scheme) and say
  so. Don't bend `noobit:bff-security` to fit. Tokens at rest go into DPAPI (`ProtectedData`,
  `CurrentUser`) or Credential Locker, never into settings files or logs.
- **Host without `host.Run()`:** WinUI owns the message loop. `StartAsync` after the first window shows,
  `StopAsync` + `Log.CloseAndFlushAsync()` when the main window closes.
- **MSTest only for UI-thread tests:** `[UITestMethod]` exists only in MSTest. Everything else stays
  xUnit v3 + NSubstitute (`noobit:dotnet-testing`).
- **EF Core on .NET 10 = 10.0.x** (EF Core 11 targets net11.0 only). SQLite + `AddDbContextFactory`
  for local data (`noobit:sqlite`, `noobit:data-access`); one context per operation, never one held by
  a ViewModel.
- **`HttpClient` via `AddHttpClient<T>().AddStandardResilienceHandler()`** like the backend
  (`noobit:aspnet-backend`), plus cancellation tied to navigation.

## Quick reference

| Thing | Value |
|---|---|
| Packages | `Microsoft.WindowsAppSDK` 2.7.0 · `Microsoft.Windows.SDK.BuildTools` 10.0.28000.3231 · `CommunityToolkit.Mvvm` 8.4.2 · `CommunityToolkit.WinUI.Controls.SettingsControls` 8.3.261203 · `Microsoft.Extensions.Hosting` 10.0.15 · `Serilog.Extensions.Hosting` 10.0.0 · `Serilog.Sinks.File` 8.0.0 |
| TFM / min OS | `net10.0-windows10.0.26100.0` / `10.0.17763.0` (Windows 10 1809) |
| Build / test | `dotnet build MyApp.slnx -c Release` (RID defaults to host arch) · `dotnet test --project tests/MyApp.Core.Tests/MyApp.Core.Tests.csproj` |
| Smoke test | `pwsh -NoProfile -File tools/Test-AppSmoke.ps1 -Exe artifacts/win-x64/MyApp.exe -DataFolder MyCompany/MyApp` |
| Publish | `dotnet publish src/MyApp/MyApp.csproj -c Release -r win-x64 -o artifacts/win-x64` (trimmed + R2R by default) · add `-p:PublishAot=true -p:PublishReadyToRun=false` for AOT (needs the MSVC build tools and `vswhere` on PATH) |
| MSIX | `-p:GenerateAppxPackageOnBuild=true -p:UapAppxPackageBuildMode=SideloadOnly -p:AppxBundle=Never -p:AppxPackageDir=<dir>\` on a packaged project |
| Crash triage | `%LocalAppData%\<Company>\<App>\logs` → Event Viewer *Application* (`0xc000027b`) → WER dump → WinDbg `!pde.dse` |
| Runtime family | `Microsoft.WindowsAppRuntime.2` (major-versioned since 2.0) |

## Common mistakes

| Mistake | Consequence | Fix |
|---|---|---|
| Starting on Windows App SDK 1.8 "because the APIs are known" | Out of servicing, misses the 2.x crash fixes | 2.7.0 (latest 2.x patch) |
| Only `Application.UnhandledException` | `async void`/command exceptions kill the app silently | All four guards (rule 2) |
| `e.Handled = true` but no routing sync context | Handler never runs, so the "keep alive" never happens | Install `ExceptionRoutingSynchronizationContext` |
| `{x:Bind Vm.Name}` without mode | Shows the initial value forever | `Mode=OneWay` |
| `ObservableCollection` from the Core lib bound without the assembly attribute | Release/AOT build: empty list + NullReferenceException | `GeneratedWinRTExposedExternalType` (rule 4) |
| `AppWindow.Presenter is OverlappedPresenter` | Min size/maximize silently off under AOT | `GetOverlappedPresenter()` |
| `new ContentDialog { … }.ShowAsync()` from a ViewModel | ArgumentException (no XamlRoot), wrong theme, 0x80000019 on overlap | `IDialogService` (rule 8) |
| `Items.Add` after `Task.Run` / in a timer | `RPC_E_WRONG_THREAD` | Return data from `Task.Run`, mutate after `await` |
| `PreferredMinimumWidth = 500` (DIPs assumed) | Too small on high-DPI screens | × `RasterizationScale`, recompute on `XamlRoot.Changed` |
| Launching the packaged app's `bin\…\App.exe` directly | `Class not registered (0x80040154)` in the Deployment Manager auto-initializer *(verified)* | F5 / `dotnet run` with BuildTools.WinApp / install the MSIX |
| `ApplicationData.Current` in an unpackaged app | `0x80073D54` | JSON under `%LocalAppData%` or `ApplicationData.GetForUnpackaged` |
| `Application.Current.RequestedTheme = …` at runtime | Throws | Root element `RequestedTheme` + title bar `PreferredTheme` |
| `ExtendsContentIntoTitleBar="True"` in XAML | XAML error | Set it in code |
| ListView inside a `StackPanel`/`ScrollViewer` | No virtualization: slow, memory-heavy | Star-sized Grid row |
| Async save in `Closing` without cancelling | Settings lost at exit | Cancel → await → `Close()` (rule 11) |
| `PublishTrimmed=false` "because WinUI isn't trim-safe" | 260 MB instead of ~150 MB, slower start | Trim (template default) + rule 4 + smoke-test the publish output |

## Review checklist

What the `stack-reviewer` agent flags in a diff touching this area; the reasons are in the sections above:

a `Microsoft.WindowsAppSDK` version below the latest 2.x patch (1.x is out of servicing), AnyCPU, unpinned `WindowsSdkPackageVersion`. In `App`, any of the four crash guards missing, especially the `ExceptionRoutingSynchronizationContext` (without it `async void`/async `[RelayCommand]` exceptions kill the process with 0xC000027B and no handler runs). `DispatcherQueue.TryEnqueue` callbacks that can throw (needs `TryEnqueueSafe`/try-catch). WinUI or `Windows.*` types in ViewModels. `[ObservableProperty]` on fields (MVVMTK0045). Changing data bound with `x:Bind` without `Mode=OneWay`/`TwoWay`, or `{Binding}`. Collections/arrays from the Core library bound to `ItemsSource` without a `GeneratedWinRTExposedExternalType` attribute, or exposed as interface types filled by collection expressions (trimmed/AOT crash). `AppWindow.Presenter is OverlappedPresenter` (always false under AOT). A `ContentDialog` shown without `XamlRoot`, theme copy and the dialog gate. `Windows.Storage.ApplicationData.Current` or `Windows.Storage.Pickers` without window init in code that can run unpackaged. Collection mutation inside `Task.Run`. `PreferredMinimumWidth` set from DIPs without the rasterization scale. Async work in `AppWindow.Closing` without cancel-then-close. Lists inside `StackPanel`/`ScrollViewer`. `requireAdministrator` manifests. Missing `AutomationId` on controls the smoke test drives.

## Official docs — verify, don't guess

- Windows App SDK release notes (stable 2.x) and known issues: https://learn.microsoft.com/windows/apps/windows-app-sdk/release-notes/windows-app-sdk-2-0?pivots=stable · release channels and lifecycle: https://learn.microsoft.com/windows/apps/windows-app-sdk/release-channels
- WinUI overview / controls: https://learn.microsoft.com/windows/apps/winui/ · WinUI Gallery source: https://github.com/microsoft/WinUI-Gallery
- Architecture patterns (layers, DI lifetimes): https://learn.microsoft.com/windows/apps/develop/architecture-patterns
- Threading migration (DispatcherQueue, stowed exceptions): https://learn.microsoft.com/windows/apps/windows-app-sdk/migrate-to-windows-app-sdk/guides/threading
- x:Bind: https://learn.microsoft.com/windows/apps/develop/platform/xaml/x-bind-markup-extension
- Windowing: https://learn.microsoft.com/windows/apps/develop/ui/manage-app-windows · title bar: https://learn.microsoft.com/windows/apps/develop/title-bar
- Packaging and deployment: https://learn.microsoft.com/windows/apps/package-and-deploy/ · project properties: https://learn.microsoft.com/windows/apps/package-and-deploy/project-properties
- CsWinRT trimming/AOT: https://github.com/microsoft/CsWinRT/blob/master/docs/aot-trimming.md
- MVVM Toolkit: https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/
- Microsoft's own WinUI agent skills (useful cross-check, not a substitute for these rules): https://github.com/microsoft/win-dev-skills
- Prefer the `microsoftdocs` MCP tools for learn.microsoft.com pages.

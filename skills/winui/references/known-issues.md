# Known WinUI caveats — symptom → cause → status (2.7.0) → fix

Status legend:
- **V**: reproduced in December 2026 on 2.7.0 (Debug/trimmed/AOT where relevant).
- **BY-DESIGN**: permanent platform behaviour.
- **FIXED x.y**: fixed in that release; stay on the latest 2.x.
- **OPEN**: no stable fix yet.

Sources are Microsoft Learn (Windows App SDK release notes, migration guides, API docs) and
microsoft-ui-xaml issues; the issue numbers are given.

## Crashes and exceptions

| Symptom | Cause | Status | Fix |
|---|---|---|---|
| Process disappears, Event Viewer `0xc000027b` (faulting `CoreMessagingXP.dll`), no log | Exception escaped an `async void`/async handler/async `[RelayCommand]`; WinUI's sync context fail-fasts without raising any handler | **V**: reproduces on 2.7.0 although #10447/#5221 are closed upstream (#11253 fix merged to main after 2.7.0) | Routing sync context + four guards (SKILL rule 2) |
| Same, from a `DispatcherQueue.TryEnqueue` lambda | Callback exceptions fail-fast | **V** | `TryEnqueueSafe` / try-catch inside |
| `0xc000027b` with only an HRESULT, no managed stack | Stowed exception: the real error was stored earlier | BY-DESIGN; dumps improved in 2.6.4 (DispatcherQueue callbacks) and 2.5.1 (self-contained MSIX WER dumps) | App log first. Otherwise WER LocalDumps + WinDbg `!pde.dse`; the first stowed exception is usually the cause |
| Debugger stops in `App.g.i.cs` `Debugger.Break()` | Generated Debug-only hook | BY-DESIGN | Useful; define `DISABLE_XAML_GENERATED_BREAK_ON_UNHANDLED_EXCEPTION` only if it gets in the way |
| Startup fail-fast with `<Image Source=""/>` | Empty URI | BY-DESIGN | Set `Source` only when valid |
| `E_POINTER` crash: `null` items in a virtualized list | UWP placeholder pattern | BY-DESIGN | Non-null sentinel items |
| `STATUS_STACK_BUFFER_OVERRUN` using `Windows.Data.Html.HtmlUtilities` or the UWP `WebView` | Unsupported in desktop apps | BY-DESIGN | WebView2 / an HTML library |
| Assorted crashes: ListView Tab after updates, NavigationView pane, `UniformGridLayout`, AutoSuggestBox/popup teardown, `ItemsView.StartBringItemIntoView`, shutdown AV with a live `TextBox`, `Window.DispatcherQueue` from a dead thread, ARM64EC start, keyboard accelerators with punctuation keys | Platform bugs | FIXED across 2.0.1–2.7.0 | Stay on the latest 2.x patch |

## Threading and UWP leftovers

| Symptom | Cause | Status | Fix |
|---|---|---|---|
| `COMException 0x8001010E` RPC_E_WRONG_THREAD on `Items.Add` | Collection/UI touched off the UI thread | **V**, BY-DESIGN | Mutate after `await`; marshal with `DispatcherQueue` |
| `this.Dispatcher` is `null` → NullReferenceException | `Window.Dispatcher`/`CoreDispatcher` are gone | **V**, BY-DESIGN | `DispatcherQueue` |
| `DispatcherQueue.GetForCurrentThread()` returns `null` | Called on a worker thread | **V** | Capture the queue on the UI thread |
| `Window.Current` null; `GetForCurrentView()` throws; no `CoreWindow` | No CoreWindow in desktop apps | BY-DESIGN | Own window reference; `XamlRoot.RasterizationScale`; `AppWindow`; `InputKeyboardSource.GetKeyStateForCurrentThread` |
| Re-entrancy surprises while a dialog/COM call pumps messages | Standard STA instead of UWP's ASTA | BY-DESIGN | Commands with `AllowConcurrentExecutions = false`; re-entrancy flags |
| `MessageDialog`, old pickers, share UI throw "Invalid window handle" (0x80070578) | Need an owner HWND | BY-DESIGN | `InitializeWithWindow.Initialize(obj, hwnd)` or the WinUI replacement |

## Dialogs and popups

| Symptom | Cause | Status | Fix |
|---|---|---|---|
| `ArgumentException 0x80070057` "This element does not have a XamlRoot…" | `ContentDialog` (or code-created `Popup`) without `XamlRoot` | **V**, BY-DESIGN | `XamlRoot = root.XamlRoot` |
| `COMException 0x80000019` "Only a single ContentDialog can be open at any time." | Second dialog while one is open (same thread, any window) | **V**, BY-DESIGN | One `DialogService` with a `SemaphoreSlim` |
| Dialog dark while the app is set to Light (or vice versa) | Dialogs don't inherit an element-level theme override | **V** | `RequestedTheme = root.ActualTheme` |
| Code-created dialog looks unstyled | No default style applied | BY-DESIGN | `Style = DefaultContentDialogStyle` |

## Windows

| Symptom | Cause | Status | Fix |
|---|---|---|---|
| No `MinWidth` on `Window`; window can shrink to nothing | Not in stable XAML | FIXED 1.7 via `OverlappedPresenter.PreferredMinimum*` | **V**: physical px, clamps user drag too; × `RasterizationScale` |
| `Resize(1200, 800)` tiny at 150 % | `AppWindow` uses physical pixels; `Window.Bounds` uses DIPs | **V**, BY-DESIGN | Convert with the scale |
| Min size / maximize / placement code does nothing in the AOT build | `Presenter is OverlappedPresenter` is false under AOT | **V** | `Kind` check + `As<OverlappedPresenter>()` |
| Window position not remembered, or restored off-screen | No stable placement API (`GetCurrentPlacement`/`PlacementId` are experimental) | **V** pattern, OPEN | Save restored bounds + maximized; clamp into the nearest work area |
| White/black flashes when resizing | DirectComposition island lag | OPEN (#5148) | Accept; theme/Mica background; light `SizeChanged` |
| `ExtendsContentIntoTitleBar` in XAML errors; controls in a custom title bar don't get clicks | Code-only property; passthrough regions | BY-DESIGN / FIXED 2.1.3 with the `TitleBar` control | `TitleBar` control, set in code |
| Caption buttons stay light in dark mode | `PreferredTheme` defaults to `Legacy` | BY-DESIGN | `AppWindow.TitleBar.PreferredTheme` |
| `PreferredHeightOption = Tall` throws | Requires `ExtendsContentIntoTitleBar` | BY-DESIGN | Set that first |
| App exits when the main window is hidden/closed (tray app) | `DispatcherShutdownMode.OnLastWindowClose` | BY-DESIGN | `OnExplicitShutdown` + cancel `Closing` |
| Second app instance starts | Multi-instance by default | BY-DESIGN | `AppInstance.FindOrRegisterForKey` (app-architecture §11) |
| Presenter errors: "Invalid combination: Border=false, TitleBar=true", "The window should have an owner when IsModal=true" | API constraints | BY-DESIGN | Valid combinations; owner via `GWLP_HWNDPARENT` |
| No splash screen | Not provided for desktop apps (#4055) | OPEN | Show the window immediately with a loading state |
| Mica missing | Windows 10 / non-transparent backgrounds / System Composition Engine | BY-DESIGN | Transparent root, default engine |

## Storage, identity, resources

| Symptom | Cause | Status | Fix |
|---|---|---|---|
| `InvalidOperationException 0x80073D54` "The process has no package identity" | `Windows.Storage.ApplicationData.Current` unpackaged | **V** | JSON in LocalAppData, or `Microsoft.Windows.Storage.ApplicationData.GetForUnpackaged` (**V**; ≥ 2.4.0 for the right registry path) |
| Packaged app can't write next to its exe; logs "missing" at `%LocalAppData%` | Package folder read-only; AppData writes redirected per package | BY-DESIGN | Write to LocalAppData; offer an "Open logs folder" command |
| `ResourceLoader.GetForCurrentView()` throws | UWP API | BY-DESIGN | `Microsoft.Windows.ApplicationModel.Resources.ResourceLoader` |
| `x:Uid` runtime error | Key property doesn't exist on the element type | BY-DESIGN | `Name.Content` for Buttons, etc. |
| Language override ignored unpackaged / not applied to loaded UI | MRT uses the system display language; no live refresh | BY-DESIGN | Restart/recreate the frame |
| WebView2 "Unable to create user data folder, Access Denied" when installed in Program Files | Default UDF next to the exe | BY-DESIGN | `CoreWebView2Environment.CreateWithOptionsAsync(null, <LocalAppData>\…\WebView2, …)` before `EnsureCoreWebView2Async`; no XAML `Source` |

## Build, trimming, AOT

| Symptom | Cause | Status | Fix |
|---|---|---|---|
| Release/published build: empty `ListView`, log shows `NullReferenceException` in `WinRT.TypeExtensions.GetAbiToProjectionVftblPtr` | Generic collection from a non-CsWinRT library crosses the ABI under trimming | **V** | `[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(ObservableCollection<T>))]` + `AllowUnsafeBlocks` |
| AOT build: `E_INVALIDARG 0x80070057` in `IItemsControlMethods.set_ItemsSource` | Collection expression / unregistered array | **V** | Concrete `T[]`/`ObservableCollection<T>` + the attribute |
| `{Binding}` silently empty in Release | Reflection binding trimmed | BY-DESIGN | `x:Bind` (or `[GeneratedBindableCustomProperty]` on a partial class) |
| MVVMTK0045 warning | `[ObservableProperty]` on a field | BY-DESIGN | Partial property |
| `XamlCompiler.exe exited with code 1` without details | Lost compiler output | FIXED 1.8.8 / 2.1.3 | Latest 2.x; `-bl` / VS build |
| False `InitializeComponent`/`x:Name` errors in VS Code | Design-time build | FIXED 2.6.4 | Latest 2.x |
| No XAML designer | Not supported for WinUI 3 | OPEN | Hot Reload + Live Visual Tree |
| Hot Reload does nothing | Ctrl+F5, elevated, or unsupported edit (new handlers/classes, `x:Uid`) | BY-DESIGN | F5 unelevated; rebuild for structural edits |

## Elevation

Running the UI elevated breaks drag & drop (`E_UNEXPECTED` on reorder, no Explorer drops), app
notifications (silent failure), `Windows.Storage.Pickers` (throws) and Hot Reload. Keep `asInvoker`;
move admin work into a helper process.

## Missing controls (stable 2.7)

There is no DataGrid (the community `WinUI.TableView` or a custom `ItemsView` instead), no tray icon
(`H.NotifyIcon.WinUI`), no CaptureElement (`MediaPlayerElement` + frame source), and no stable
InkCanvas or charts (experimental only). Don't ship experimental-channel packages.

## Memory

| Leak | Status | Mitigation |
|---|---|---|
| Closed window with a `Page` as content whose `XamlRoot` was used (#12833) | OPEN in 2.6.5/2.7 | Reuse windows, `UserControl` root, `Content = null` on close |
| `x:Bind` in a `Window` subclass keeps the window alive (#7282) | Fix merged, release unconfirmed | No `x:Bind` on the Window itself; host a page/control |
| ItemsRepeater recycled elements | FIXED 2.1.3 | — |
| App-side: long-lived events (`AppWindow.Changed`, singletons, timers) referencing pages; `NavigationCacheMode=Required` everywhere; `StrongReferenceMessenger` without unregister | App bug | Unsubscribe in `Unloaded`/`Closed`; cache only list pages; `WeakReferenceMessenger` |

Measure leaks without the debugger attached: Hot Reload keeps objects alive.

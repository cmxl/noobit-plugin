# Testing WinUI apps

General conventions (xUnit v3 on Microsoft.Testing.Platform, NSubstitute, naming, `TestContext.Current.
CancellationToken`) live in `noobit:dotnet-testing`. This file covers the WinUI seams.

| Layer | What it proves | Tooling | Runs on |
|---|---|---|---|
| ViewModels, settings, domain services (`MyApp.Core`) | Commands, CanExecute, cancellation on navigation, error paths, persistence | xUnit v3 + NSubstitute, `net10.0` | any OS, any CI agent |
| Infrastructure (EF Core SQLite, HTTP clients) | Real queries/migrations, resilience behaviour | xUnit v3, real SQLite file / `WebApplicationFactory` of the API (`noobit:dotnet-testing`) | any CI agent |
| XAML-thread code (custom controls, converters, UI services) | Code that must create WinUI objects | MSTest `[UITestMethod]` (`dotnet new winui-unittest`) | Windows, non-elevated, Windows App SDK runtime present |
| Whole app smoke (published build) | Starts, navigates, persists, survives trimming/AOT, min size, placement | UI Automation (FlaUI or Appium WinCore driver) | Windows with an interactive desktop |

Most behaviour belongs in the first row. That is why ViewModels may not reference WinUI types
(SKILL.md rule 3).

## 1. ViewModel tests (verified: template's 10 tests pass)

`tests/MyApp.Core.Tests/MyApp.Core.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="xunit.v3" />
    <PackageReference Include="NSubstitute" />
    <Using Include="Xunit" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\MyApp.Core\MyApp.Core.csproj" />
  </ItemGroup>
</Project>
```

Which behaviour each test pins (see the template's `HomeViewModelTests` / `SettingsStoreTests`):

```csharp
[Fact]
public async Task OnNavigatedFrom_WhileLoading_CancelsTheLoad()
{
    var gate = new TaskCompletionSource<IReadOnlyList<string>>();
    CancellationToken seen = default;
    _source.LoadAsync(Arg.Do<CancellationToken>(t => seen = t)).Returns(gate.Task);
    var sut = CreateSut();

    var loading = sut.OnNavigatedToAsync(null);
    sut.OnNavigatedFrom();
    gate.SetCanceled(seen);
    await loading;

    Assert.True(seen.IsCancellationRequested);
    Assert.False(sut.IsLoaded);
    Assert.False(sut.HasError);   // cancellation is not an error
}
```

Test for every ViewModel:

- the happy path, with the effect on bound state (`Items`, `IsLoaded`, `CanExecute`);
- that expected failures (`IOException`, `HttpRequestException`) become UI state or a dialog call
  instead of an exception (an escaped exception means rule 2's crash path);
- that a picker cancel (`null` path) does nothing;
- that `OnNavigatedFrom` cancels in-flight work;
- that commands are disabled while running or when not allowed.

There is no UI thread in these tests: `await` continuations run on the thread pool. That's fine because
the ViewModels don't touch UI objects. If a test needs ordering guarantees, await the command's
`ExecuteAsync` rather than `Execute`.

With `TreatWarningsAsErrors`, xUnit v3's analyzer **xUnit1051** fails the build when a call inside a test
passes `default` for a `CancellationToken`, including NSubstitute specs such as
`DidNotReceiveWithAnyArgs().SaveAsync(x, default)`. Pass `TestContext.Current.CancellationToken` instead.

Settings/persistence: round-trip through a temp directory, a corrupt file falls back to defaults, and no
`.tmp` file remains after a write.

## 2. UI-thread tests (MSTest, only when needed)

For code that must create XAML objects (a templated control, a converter returning brushes):
`dotnet new install Microsoft.WindowsAppSDK.WinUI.CSharp.Templates` → `dotnet new winui-unittest`. It
is MSTest because `[UITestMethod]` (which runs on the app's dispatcher) only exists there. MSTest 4.5 +
MTP is unpackaged by default; run it with
`dotnet test --project tests/MyApp.UiTests/MyApp.UiTests.csproj -c Release -a x64`. Don't use
`dotnet exec`, which breaks resource loading. Agents must be non-elevated and have the matching runtime
or a self-contained build. Not exercised for this skill; follow the template's README.

## 3. UI automation smoke test of the published app

This is the gate that catches Release-only failures (trimming/AOT, rules 4 and 6), startup crashes and
persistence bugs. Run it against the **publish output** for every build mode you ship. Give every
control you drive an `AutomationProperties.AutomationId`.

The template ships it as [`tools/Test-AppSmoke.ps1`](../templates/MyApp/tools/Test-AppSmoke.ps1). It
uses plain `System.Windows.Automation`, so no package or server is needed. Extend it with each feature's
happy path. It passed against the template in Debug, trimmed + R2R and Native AOT:

1. Clear `%LocalAppData%\<Company>\<App>`, start the exe, wait for the main window handle.
2. The list shows items (realized children > 0: catches the trimming crash) and fewer than the total
   (virtualization works).
3. `SetWindowPos` to 100×100: the window stays at the minimum size in physical pixels.
4. Move/resize to a known rect, navigate to Settings (NavigationView items expose
   `SelectionItemPattern`, not `InvokePattern`), change the theme via the ComboBox
   (`ExpandCollapsePattern` + `SelectionItemPattern`).
5. Close via `WindowPattern.Close()`: exit code 0, `settings.json` contains the theme and the rect.
6. Restart: the same rect. Maximize, close, restart: maximized, and restoring returns to the saved rect.
7. Start with `--selftest-crash`: the app survives an exception escaping `async void` and logs it (§4).
8. The log has no other `[ERR]`/`[FTL]` lines.

Tooling, December 2026:

| Tool | Status | Use |
|---|---|---|
| **FlaUI** (UIA3, in-process .NET) | Last release 5.0.0 (Feb 2025), usable | xUnit-hosted smoke tests without a server |
| **Appium WinCore driver** | Official replacement for the archived Appium Windows driver, UIA-based | Teams already on Appium/WebDriver |
| NovaWindows driver | Community drop-in alternative | Same |
| WinAppDriver / `appium-windows-driver` | Unmaintained / **archived 2026-11-07** (Microsoft's testing page still lists them) | Don't start new suites on them |
| Plain `System.Windows.Automation` from pwsh | No package needed | Quick local smoke scripts (what verified this skill) |
| Accessibility Insights / Axe.Windows | Maintained | Automated a11y checks in the same run |

Driving dialogs and pickers:
- `ContentDialog` buttons have AutomationIds `PrimaryButton`, `SecondaryButton` and `CloseButton`
  (`InvokePattern`).
- The Windows App SDK `FileSavePicker` shows the classic Save As dialog (class `#32770`) as a child of
  the main window. On Windows 11 26100 its file-name box (class `Edit`, id `1001`) and Save button
  (id `1`) report as `Pane` without Value/Invoke patterns. Send `WM_SETTEXT` (0x000C) and `BM_CLICK`
  (0x00F5) to their `NativeWindowHandle`. Id `1001` isn't unique (the address bar uses it too), so
  filter by class `Edit`.
- PowerShell: a function returning a one-element array returns a scalar. Wrap results in `@(...)`
  before indexing.
- The script stops leftover app processes in `finally` and deletes the per-user data folder after a
  passing run (it keeps the folder, logs included, when a check fails).

UIA needs an interactive desktop: hosted agents run as a service, so use a self-hosted agent in
interactive mode, or a manual release step with the script.

## 4. Crash-guard regression test

Rule 2 is easy to lose in a refactor. The template's `App.OnLaunched` runs `SelfTestCrash()` (an
`async void` that throws) when started with `--selftest-crash`. The smoke test asserts the process is
**still running** and the log contains the exception. Without the routing context the process exits with
`0xC000027B` and logs nothing. The argument is harmless in production: the user sees the error dialog,
and the app keeps running.

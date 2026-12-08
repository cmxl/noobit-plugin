# Design: `winui` skill (WinUI 3 / Windows App SDK desktop apps)

**Date:** 2026-12-08
**Status:** implemented
**Ships as:** v1.13.0

## Motivation

The plugin covered only browser-facing full-stack work. WinUI 3 desktop apps are a recurring need, and
WinUI has a reputation for crashes and caveats that keep developers away. The goal is a skill that lets
Claude build full desktop apps that **don't** hit those caveats, with the same verification bar as
`grafana`/`discord`: claims verified live, a tested artifact, evals and review integration.

## Research and baseline

Research covered three parallel tracks against Microsoft Learn, Windows App SDK release notes,
microsoft-ui-xaml issues and devblogs:
1. setup, build and deploy;
2. known bugs and caveats (~60 entries);
3. architecture and testing.

Current state: Windows App SDK **2.7.0** (2.x SemVer since 2026-04-29). 1.8 has been out of servicing
since 2026-09-24. Template Studio is dead, and the Appium Windows driver was archived on 2026-11-07.

The baseline was a fresh agent **without** the skill building a notes app (NavigationView, dialogs, export
picker, persisted theme, window placement, tests). It produced a good app but:
- chose Windows App SDK **1.8** (out of servicing);
- relied on `Application.UnhandledException` + `Handled = true` for "async void continuations". On
  2.7.0 that handler **never runs** for those exceptions; the process dies with 0xC000027B;
- subclassed the WndProc (`WM_GETMINMAXINFO`) for the minimum size, unsure of
  `PreferredMinimumWidth` units;
- disabled trimming ("WinUI isn't trim-safe"): 262 MB output;
- used no Generic Host or Serilog (stack deviation) and a hand-rolled logger.

## Verified findings that shaped the rules (probe app + reference app, 2.7.0, 150 % scaling)

- `async void` / async event handler / async `[RelayCommand]` exceptions → 0xC000027B, no handler. A
  custom `SynchronizationContext` installed in the `App` constructor that calls
  `WinRT.ExceptionHelpers.ReportUnhandledError` routes them to `Application.UnhandledException`.
  `DispatcherQueue.TryEnqueue` callbacks still fail-fast, hence `TryEnqueueSafe`.
- Trimmed build: an `ObservableCollection<T>` from the plain `net10.0` Core library bound to `ItemsSource`
  throws NRE in `GetAbiToProjectionVftblPtr`. AOT: a collection expression / array → `E_INVALIDARG`.
  Fix: `[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(…))]` + concrete types.
- Native AOT: `AppWindow.Presenter is OverlappedPresenter` is always false → use `Kind` + `As<T>()`.
- `PreferredMinimumWidth/Height` are physical pixels and clamp user dragging too.
- `ContentDialog`: exact exceptions for a missing XamlRoot / a second dialog; dialogs don't inherit an
  element theme override.
- `dotnet build -o` output dies with `XamlParseException`. An unpinned projection pack
  (`WindowsSdkPackageVersion`) picked `.57` on a RID-specific restore → IL2104 trim warnings fail the
  publish.
- The loose exe of a packaged project → `Class not registered` in the Deployment Manager auto-initializer.
- MSIX builds from `dotnet build -p:GenerateAppxPackageOnBuild=true`. Install/run of the MSIX was **not**
  verified: Developer Mode is off on the verification machine.

## Decision

One skill, `winui`, shaped like `grafana`:
- `SKILL.md`: version facts, 18 core rules, stack-fit deviations, quick reference, mistakes table, docs.
- `references/`: `project-setup.md`, `app-architecture.md`, `known-issues.md`, `testing.md`.
- `templates/MyApp`: a complete, compiled and smoke-tested solution, plus `tools/Test-AppSmoke.ps1`
  (UI Automation; passes in Debug, trimmed + R2R and Native AOT, including a `--selftest-crash`
  regression check for the crash guard).

Defaults:
- unpackaged + self-contained (works without Developer Mode and verified end to end), with a decision
  table for MSIX;
- ViewModels in a `net10.0` library, tested with xUnit v3;
- MSTest only for `[UITestMethod]`.

Integration:
- `stack-reviewer` dimension 11;
- `/noobit:surgical` skill list;
- `CLAUDE.md.example` stack row;
- README;
- `plugin.json` 1.13.0;
- `.xaml` edits now reach the post-edit hook (touched-file tracking for the Stop gate);
- the no-noobit negative eval;
- 5 trigger evals (3 positive, WPF/MAUI negative) and 2 behaviour evals.

## Result with the skill (GREEN)

The same notes-app prompt, given to a fresh agent with the skill, produced:
- Windows App SDK 2.7.0 with pinned build tools and projection;
- all four crash guards and the `--selftest-crash` check;
- ViewModels in the Core library;
- correct dialog, picker and minimum-size handling;
- trimmed + R2R publish at 154 MB; the Native AOT build also passed;
- 40 unit tests;
- a 16-check UI Automation smoke test that passed on the trimmed and the AOT build.

Its feedback was folded in:
- the `.pri` name;
- picker/ContentDialog UIA tips;
- xUnit1051;
- function-binding and `SelectedItem` notes;
- keyboard accelerators;
- smoke-script cleanup;
- `.gitignore`;
- AOT size.

The stack-reviewer findings were fixed and re-verified in Debug, trimmed and AOT builds:
- normal bounds kept while maximized;
- Release restore for lock files;
- shutdown moved into `Closing`;
- close re-entrancy;
- `Send` propagation;
- no `x:Bind` in Window XAML;
- `SettingsViewModel` tests;
- explicit exit on startup failure.

## Non-goals

WPF, WinForms, .NET MAUI, UWP, C++/WinRT, packaged-app install automation, and Store submission
automation.

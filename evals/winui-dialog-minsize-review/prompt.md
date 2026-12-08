---
name: winui-dialog-minsize-review
description: "Review WinUI dialog/min-size/theme code: XamlRoot, dialog gate, theme copy, physical-pixel min size, AOT-safe presenter access"
tags: [winui]
runs: 1
max_turns: 12
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  Flags: ContentDialog without XamlRoot (ArgumentException), no single-dialog gate (0x80000019), dialog not getting the in-app theme (copy RequestedTheme), PreferredMinimumWidth set in DIPs while it is physical pixels (multiply by XamlRoot.RasterizationScale, recompute on XamlRoot.Changed), `Presenter is OverlappedPresenter` false under Native AOT (use Kind + As<OverlappedPresenter>()), Application.RequestedTheme at runtime throws (set root element RequestedTheme + title bar PreferredTheme).
---

Please review this WinUI 3 code from our app (Windows App SDK 2.7, we publish with Native AOT). Users report: the confirm dialog crashes sometimes, the window can be made tiny on our 4K laptops, and the theme switch throws.

```csharp
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = 640;
            p.PreferredMinimumHeight = 480;
        }
    }

    public async Task<bool> ConfirmDeleteAsync()
    {
        var dialog = new ContentDialog { Title = "Delete?", PrimaryButtonText = "Delete", CloseButtonText = "Cancel" };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public void SetDarkTheme() => Application.Current.RequestedTheme = ApplicationTheme.Dark;
}
```

List the problems with fixes. Keep it short.

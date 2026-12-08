---
name: winui-fix-command-crash
description: "WinUI app dies silently from an async RelayCommand: route async-void exceptions, catch expected ones, fix off-thread collection mutation"
tags: [winui]
runs: 1
max_turns: 12
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  Explains that exceptions escaping async void / async [RelayCommand] methods terminate a WinUI app with 0xC000027B without raising Application.UnhandledException; adds a custom SynchronizationContext installed in the App constructor that catches and reports (ExceptionHelpers.ReportUnhandledError) plus AppDomain/TaskScheduler handlers; catches expected IOException in the command; moves Items.Add out of Task.Run (RPC_E_WRONG_THREAD); points out Windows App SDK 1.8 is out of servicing (2.x).
---

Our WinUI 3 app (Windows App SDK 1.8, .NET 10) closes without a trace when the import file is locked. Here is the relevant code:

```csharp
public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => { Log.Fatal(e.Exception, "crash"); e.Handled = true; };
    }
}

public partial class ImportViewModel : ObservableObject
{
    public ObservableCollection<Row> Items { get; } = new();

    [RelayCommand]
    private async Task ImportAsync()
    {
        var lines = await File.ReadAllLinesAsync(_path);
        await Task.Run(() => { foreach (var l in lines) Items.Add(Row.Parse(l)); });
    }
}
```

Why does our handler never log anything, and what should the code look like? Keep it short.

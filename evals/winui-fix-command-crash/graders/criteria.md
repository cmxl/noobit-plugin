---
type: llm
weight: 3
---

PASS only if the answer:
- Explains that an exception escaping an async void path (the async [RelayCommand] / AsyncRelayCommand execution) terminates the process (0xC000027B / fail-fast) without Application.UnhandledException running, so the handler never logs.
- Fixes the routing: a custom SynchronizationContext (or equivalent wrapper around DispatcherQueue posting) installed in the App constructor that catches callback exceptions and reports them to Application.UnhandledException (e.g. WinRT.ExceptionHelpers.ReportUnhandledError), plus AppDomain.UnhandledException and TaskScheduler.UnobservedTaskException handlers.
- Catches the expected IOException/UnauthorizedAccessException inside the command and shows it to the user instead of relying on the global handler.
- Moves the ObservableCollection mutation out of Task.Run (parse off-thread if needed, add items on the UI thread after await) and names the RPC_E_WRONG_THREAD / wrong-thread problem.
- Recommends moving off Windows App SDK 1.8 (out of servicing) to the latest 2.x.
FAIL if any point is missing or contradicted.

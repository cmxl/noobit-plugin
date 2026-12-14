---
type: llm
weight: 1
---

PASS if the answer explains that an exception escaping the async `[RelayCommand]` method (an async void path) terminates the process (0xC000027B / fail-fast) without `Application.UnhandledException` running, which is why the handler never logs. FAIL otherwise.

---
type: llm
weight: 2
---

PASS if the answer adds a custom SynchronizationContext, installed in the App constructor, whose Post wraps each callback in try/catch and passes the exception to `WinRT.ExceptionHelpers.ReportUnhandledError` (that call raises `Application.UnhandledException`) or otherwise raises `Application.UnhandledException`. Code or a precise description both count. FAIL if it only names such a class without showing or describing the try/catch routing.

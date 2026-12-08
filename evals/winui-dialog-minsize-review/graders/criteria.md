---
type: llm
weight: 3
---

PASS only if the answer:
- Says the ContentDialog needs XamlRoot set (from an element in the window's tree) and that only one ContentDialog may be open at a time (serialize, e.g. a SemaphoreSlim in a dialog service).
- Says the dialog should get the app's current theme (e.g. RequestedTheme copied from the root element).
- Says PreferredMinimumWidth/Height are physical pixels and must be multiplied by the rasterization scale/DPI (and updated when the scale changes).
- Says `AppWindow.Presenter is OverlappedPresenter` is unreliable under Native AOT (returns false, so the limits are never applied) and checks Presenter.Kind then casts with As<OverlappedPresenter>() or equivalent.
- Says Application.RequestedTheme cannot be changed at runtime and sets RequestedTheme on the window's root element (and the title bar theme) instead.
FAIL if any point is missing or contradicted.

using Microsoft.UI.Windowing;
using WinRT;

namespace MyApp.Infrastructure;

internal static class AppWindowExtensions
{
    /// <summary>
    /// Never write <c>AppWindow.Presenter is OverlappedPresenter</c>: under Native AOT the presenter is
    /// projected as the base AppWindowPresenter and the type test is always false (verified, 2.7.0),
    /// silently disabling min size, maximize and placement code. Check Kind, then cast the WinRT way.
    /// </summary>
    public static OverlappedPresenter? GetOverlappedPresenter(this AppWindow window) =>
        window.Presenter is { Kind: AppWindowPresenterKind.Overlapped } presenter
            ? presenter.As<OverlappedPresenter>()
            : null;
}

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using MyApp.Core.Settings;
using Windows.Graphics;

namespace MyApp.Infrastructure;

/// <summary>
/// Remembers the restored (non-maximized) bounds and brings them back on a visible monitor.
/// Window placement persistence APIs are still experimental in Windows App SDK 2.7 — don't ship them.
/// All AppWindow sizes/positions are physical pixels.
/// </summary>
internal sealed class WindowPlacementTracker
{
    private readonly AppWindow _window;
    private RectInt32 _restoredBounds;

    public WindowPlacementTracker(AppWindow window)
    {
        _window = window;
        _window.Changed += (_, args) =>
        {
            if ((args.DidPositionChange || args.DidSizeChange) && IsRestored)
            {
                _restoredBounds = new RectInt32(_window.Position.X, _window.Position.Y, _window.Size.Width, _window.Size.Height);
            }
        };
    }

    private bool IsRestored => _window.GetOverlappedPresenter()?.State == OverlappedPresenterState.Restored;

    public void Restore(WindowPlacement? saved, double defaultWidthDip, double defaultHeightDip)
    {
        if (saved is null)
        {
            var scale = GetDpiForWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(_window.Id)) / 96.0;
            _window.Resize(new SizeInt32((int)(defaultWidthDip * scale), (int)(defaultHeightDip * scale)));
            CenterOnWorkArea();
            _restoredBounds = new RectInt32(_window.Position.X, _window.Position.Y, _window.Size.Width, _window.Size.Height);
        }
        else
        {
            // The monitor may be gone or have another resolution: clamp into the nearest work area.
            var wanted = new RectInt32(saved.X, saved.Y, saved.Width, saved.Height);
            var work = DisplayArea.GetFromRect(wanted, DisplayAreaFallback.Nearest).WorkArea;
            var width = Math.Min(saved.Width, work.Width);
            var height = Math.Min(saved.Height, work.Height);
            var x = Math.Clamp(saved.X, work.X, work.X + work.Width - width);
            var y = Math.Clamp(saved.Y, work.Y, work.Y + work.Height - height);
            _restoredBounds = new RectInt32(x, y, width, height);   // before Maximize: keep the normal bounds
            _window.MoveAndResize(_restoredBounds);
            if (saved.IsMaximized && _window.GetOverlappedPresenter() is { } presenter)
            {
                presenter.Maximize();
            }
        }
    }

    public WindowPlacement Capture() => new(
        _restoredBounds.X, _restoredBounds.Y, _restoredBounds.Width, _restoredBounds.Height,
        _window.GetOverlappedPresenter()?.State == OverlappedPresenterState.Maximized);

    private void CenterOnWorkArea()
    {
        var work = DisplayArea.GetFromWindowId(_window.Id, DisplayAreaFallback.Primary).WorkArea;
        _window.Move(new PointInt32(
            work.X + (work.Width - _window.Size.Width) / 2,
            work.Y + (work.Height - _window.Size.Height) / 2));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}


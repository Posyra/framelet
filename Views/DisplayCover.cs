using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Everywhere.Interop;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

/// <summary>Keep borderless capture surfaces at the complete display bounds, never the desktop work area.</summary>
internal sealed class DisplayCover
{
    private readonly Window _window;
    private readonly PixelRect _bounds;
    private readonly Size _size;
    private bool _placing, _queued, _closed;

    public DisplayCover(Window window, PixelRect bounds, double scaling)
    {
        _window = window;
        _bounds = bounds;
        _size = new Size(bounds.Width / scaling, bounds.Height / scaling);
        window.WindowDecorations = WindowDecorations.None;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = bounds.Position;
        window.MinWidth = window.MinHeight = 1;
        window.Width = _size.Width;
        window.Height = _size.Height;
        window.CanResize = false;
        window.ShowInTaskbar = false;
        window.Topmost = true;
        window.Opened += (_, _) => { Place(); Recheck(); };
        window.PositionChanged += (_, _) => Recheck();
        window.Resized += (_, _) => Recheck();
        window.Closed += (_, _) => Retire();
    }

    public void Retire() => _closed = true;

    // Initial layout is clamped to MaxAutoSizeHint (the work area on macOS). Reassert
    // the full display on the native peer after opening, before the first paint. A
    // system full-screen transition would animate and create a new macOS Space.
    private void Place()
    {
        if (_closed || !_window.IsVisible || _window.PlatformImpl is not { } peer) return;
        _placing = true;
        try
        {
            if (Math.Abs(peer.ClientSize.Width - _size.Width) > .01 || Math.Abs(peer.ClientSize.Height - _size.Height) > .01)
                peer.Resize(_size, WindowResizeReason.Application);
            if (_window.Position != _bounds.Position) _window.Position = _bounds.Position;
        }
        finally { _placing = false; }
    }

    public void Recheck()
    {
        if (_placing || _queued || _closed || !_window.IsVisible) return;
        _queued = true;
        Dispatcher.UIThread.Post(() =>
        {
            try { Place(); }
            finally { _queued = false; }
        }, DispatcherPriority.Loaded);
    }
}

/// <summary>Other displays are shaded, never captured until the user explicitly selects one.</summary>
internal sealed class DisplayShade : Window
{
    public DisplayShade(PixelRect bounds, double density, Kit kit, int dim, IWindowHelper windows, Action<PixelPoint> choose)
    {
        Title = Of("帧贴 · 切换显示器", "Framelet · Switch display");
        _ = new DisplayCover(this, bounds, density);
        RequestedThemeVariant = kit.Theme;
        ShowActivated = false;
        Focusable = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(255 * dim / 100, 1, 230), 14, 30, 51));
        Cursor = new Cursor(StandardCursorType.Cross);
        var hint = kit.Card(Row(8, kit.Icon(Glyph.DeviceDesktop, 18, kit.Accent),
            kit.Text(Of("单击切换到此屏幕", "Click to capture this display"), 13, kit.Ink, FontWeight.Medium)), 14, 10, shadow: true).Center();
        hint.IsHitTestVisible = false;
        Content = hint;
        kit.Motion.Enter(hint, y: 5, scale: .98, duration: 183);
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            var point = this.PointToScreen(e.GetPosition(this));
            choose(bounds.Contains(point) ? point : bounds.Center);
        };
        windows.SetWindowProperties(this, WindowInputMode.NonActivating, true, WindowLayer.Overlay);
    }

    internal static IEnumerable<PixelRect> OtherScreens(PixelRect active, IEnumerable<PixelRect> screens)
    {
        var assigned = new List<PixelRect> { active };
        foreach (var rect in screens)
        {
            if (rect.Width <= 0 || rect.Height <= 0 || assigned.Any(r => r.Intersects(rect))) continue;
            assigned.Add(rect);
            yield return rect;
        }
    }
}

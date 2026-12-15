using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed partial class EditorWindow
{
    private readonly Button _guide, _smaller;
    private Button? _fitWidth;
    private Point? _manualBar, _manualHeader;

    private Border Header(bool frozen)
    {
        var name = _k.Text(Of("帧贴", "Framelet"), 13, _k.Ink, FontWeight.SemiBold);
        var title = new Border { Child = Row(6, Brand.Mark(24), name), Background = Brushes.Transparent, Padding = new Thickness(3, 0, 2, 0) };
        AttachGrip(title.Named("HeaderGrip"), false);
        _zoom.MinWidth = 37;
        _zoom.TextAlignment = TextAlignment.Center;
        var percent = _k.Surface(_zoom, Of("恢复缩放  0", "Reset zoom  0"), _canvas.ResetZoom).Named("ResetZoom");
        percent.Padding = new Thickness(1, 4);
        var zoom = Row(0, _smaller, percent, _k.Button(Glyph.ZoomIn, null, Of("放大", "Zoom in"), () => _canvas.Zoom(1.25), height: 28, iconSize: 16));
        var top = Row(2, title, _k.Divider(true));
        if (_canvas.IsLongPage)
        {
            var size = _canvas.Document.Image;
            var dimensions = _k.Text($"{size.Width} × {size.Height}", 11.5, _k.Muted, FontWeight.Medium);
            var metadata = Row(5, dimensions, _k.Divider(true));
            SizeChanged += (_, e) => metadata.IsVisible = e.NewSize.Width >= 610;
            _fitWidth = _k.Button(Glyph.ArrowsHorizontal, Of("适合宽度", "Fit width"),
                Of("适合宽度  W · 滚轮浏览 · 0 返回整页", "Fit width  W · Scroll to read · 0 for the full page"), _canvas.ToggleWidth,
                Tone.Soft, 28, 15).Named("FitWidth");
            _fitWidth.Padding = new Thickness(8, 0);
            top.Children.AddRange([metadata, _fitWidth]);
        }
        if (frozen)
        {
            _screenTools.Children.AddRange([
                _k.Button(Glyph.DeviceDesktop, null, Of("整屏  ⌘ / Ctrl + A", "Whole display  ⌘ / Ctrl + A"), SelectAll, height: 29).Named("Full"),
                _k.Button(Glyph.LayoutNavbar, null, Of("切换至窗口选择  W", "Switch to window picker  W"), () => Switch(CaptureMode.Window), height: 29).Named("Window"),
                _k.Button(Glyph.Scan, null, Of("切换至控件选择  D", "Switch to element picker  D"), () => Switch(CaptureMode.Element), height: 29).Named("Element"),
                _k.Divider(true)]);
            top.Children.Add(_screenTools);
        }
        top.Children.AddRange([zoom, _guide, _k.Divider(true),
            _k.Button(Glyph.X, null, Of("取消  Esc", "Cancel  Esc"), Cancel, height: 29).Named("Cancel")]);
        var header = _k.Card(top, 15, 5, _k.Glass, true).Named("Header");
        SizeChanged += (_, e) => name.IsVisible = e.NewSize.Width >= 550;
        return header;
    }

    private Border Hints()
    {
        var action = _askFirst ? Of("框选后提问", "Select to ask") : _scrollFirst ? Of("框选滚动区域", "Select a scrolling area") : Of("拖动框选", "Drag to capture");
        var row = Row(8, _k.Icon(_askFirst ? Glyph.Sparkles : Glyph.Crop, 17, _askFirst ? _k.Iris.Ink : _k.Accent),
            _k.Text(action, 13, _k.Ink, FontWeight.SemiBold), _k.Divider(true));
        var helpers = Row(8, _k.Keycap("C"), _k.Text(Of("取色", "Color"), 12, _k.Muted),
            _k.Keycap("F4"), _k.Text(Of("隐藏工具", "Hide tools"), 12, _k.Muted));
        row.Children.AddRange([helpers, _k.Keycap("Esc"), _k.Text(Of("取消", "Cancel"), 12, _k.Muted)]);
        var hints = _k.Card(row, 16, 9, _k.Glass, true).Named("CaptureHints");
        hints.HorizontalAlignment = HorizontalAlignment.Center;
        hints.VerticalAlignment = VerticalAlignment.Bottom;
        hints.IsHitTestVisible = false;
        hints.Margin = new Thickness(8, 22);
        SizeChanged += (_, args) => helpers.IsVisible = args.NewSize.Width >= 520;
        return hints;
    }

    private void AttachGrip(Control grip, bool tools)
    {
        grip.Cursor = new Cursor(StandardCursorType.SizeAll);
        HintTip.Set(grip, Of("拖动调整位置 · 双击复位", "Drag to move · Double-click to reset"));
        Point? offset = null;
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                if (tools) _manualBar = null; else _manualHeader = null;
                Reposition();
                return;
            }
            var panel = tools ? _bar : _top;
            offset = e.GetPosition(_floating) - new Point(Canvas.GetLeft(panel), Canvas.GetTop(panel));
            e.Pointer.Capture(grip);
        };
        grip.PointerMoved += (_, e) =>
        {
            if (offset is not { } delta || e.Pointer.Captured != grip) return;
            var at = e.GetPosition(_floating) - delta;
            if (tools) _manualBar = at; else _manualHeader = at;
            Reposition();
            e.Handled = true;
        };
        grip.PointerReleased += (_, e) =>
        {
            if (e.Pointer.Captured != grip) return;
            offset = null;
            e.Pointer.Capture(null);
            e.Handled = true;
        };
        grip.PointerCaptureLost += (_, _) => offset = null;
    }

    private void PlaceHeader(double w, double h, Rect toolbar)
    {
        if (!_k.Motion.Showing(_top)) return;
        _top.Measure(new Size(w, h));
        var size = _top.DesiredSize;
        var p = _manualHeader ?? new Point((w - size.Width) / 2, 16);
        var x = Math.Clamp(p.X, 8, Math.Max(8, w - size.Width - 8));
        var y = Math.Clamp(p.Y, 8, Math.Max(8, h - size.Height - 8));
        if (_k.Motion.Showing(_bar) && new Rect(x, y, size.Width, size.Height).Intersects(toolbar))
            y = toolbar.Center.Y < h / 2 ? h - size.Height - 14 : 14;
        Place(_top, Math.Round(x), Math.Round(y));
    }

    private void DockControls(double width, double height)
    {
        if (!_k.Motion.Showing(_bar)) { PlaceHeader(width, height, default); return; }
        var box = _canvas.View.ToView(_canvas.Scene.Crop);
        var bar = _bar.DesiredSize;
        var ink = _palette.DesiredSize;
        var paletteHeight = _k.Motion.Showing(_palette) ? ink.Height + 7 : 0;
        var total = bar.Height + paletteHeight;
        var follow = _settings.Dock == ToolbarDock.Auto && _canvas.IsFrozen;
        var x = (follow ? box.MidX : width / 2) - bar.Width / 2;
        var below = box.Bottom + 14;
        var roomBelow = follow && below + total <= height - 10;
        var top = _settings.Dock == ToolbarDock.Top;
        var y = top ? 15 : roomBelow ? below : follow && box.Top - total > 65 ? box.Top - total - 14 : height - total - 15;
        var lowerPalette = top || roomBelow;
        if (_manualBar is { } manual)
        {
            x = manual.X;
            lowerPalette = manual.Y + total <= height - 8;
            y = manual.Y - (lowerPalette ? 0 : paletteHeight);
        }
        x = Math.Round(Math.Clamp(x, 8, Math.Max(8, width - bar.Width - 8)));
        y = Math.Round(Math.Clamp(y, 8, Math.Max(8, height - total - 8)));
        var align = x + Math.Min(bar.Width, _toolRow.DesiredSize.Width + 20) / 2 - ink.Width / 2;
        Place(_bar, x, y + (lowerPalette ? 0 : paletteHeight));
        if (_k.Motion.Showing(_palette)) Place(_palette, Math.Round(Math.Clamp(align, 8, Math.Max(8, width - ink.Width - 8))), y + (lowerPalette ? bar.Height + 7 : 0));
        PlaceHeader(width, height, new Rect(x, y, bar.Width, total).Inflate(5));
    }
}

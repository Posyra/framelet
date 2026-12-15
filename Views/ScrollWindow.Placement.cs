using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Views;

internal sealed partial class ScrollWindow
{
    private bool _placed, _dragging;
    private int _placementRevision;
    private long _settleUntil;
    private IDisposable? _hintDelay;
    private string? _hoverHint;

    private void WireGrip(StackPanel grip)
    {
        grip.Background = Brushes.Transparent;
        grip.Cursor = new Cursor(StandardCursorType.SizeAll);
        Point grab = default;
        grip.PointerPressed += (_, e) =>
        {
            if (_review is not null || _isFinishing || _finalSample || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _trajectory.Complete();
            _placementRevision++;
            e.Handled = true;
            ClearHint();
            if (e.ClickCount == 2)
            {
                _placed = false;
                _settleUntil = Environment.TickCount64 + 70;
                _dock = ScrollDock.Choose(_work, _selection, _density, _dock.Expanded, forced: true, atBottom: _atBottom);
                _trajectory.To(_dock.Width, _dock.Height, _dock.Position, 186);
                return;
            }
            grab = e.GetPosition(this);
            _dragging = true;
            e.Pointer.Capture(grip);
        };
        grip.PointerMoved += (_, e) =>
        {
            if (!_dragging || e.Pointer.Captured != grip) return;
            var delta = e.GetPosition(this) - grab;
            if (Math.Abs(delta.X) + Math.Abs(delta.Y) < 1) return;
            var requested = new PixelPoint(Position.X + (int)Math.Round(delta.X * _density), Position.Y + (int)Math.Round(delta.Y * _density));
            _placed = true;
            _dock = _dock.At(requested, _work, _selection, _density);
            Position = _dock.Position;
            e.Handled = true;
        };
        grip.PointerReleased += (_, e) =>
        {
            if (e.Pointer.Captured != grip) return;
            e.Pointer.Capture(null);
            e.Handled = true;
        };
        grip.PointerCaptureLost += (_, _) =>
        {
            _dragging = false;
            _settleUntil = Environment.TickCount64 + 70;
        };
    }

    // A native tooltip can sit outside the excluded window and leak into the
    // capture. Reuse the status line for quiet hints after a deliberate hover.
    private void WireHints(Control grip)
    {
        Hint(grip, Of("拖动移动 · 双击复位", "Drag · Double-click to reset"));
        Hint(_pause, Of("暂停 / 继续", "Pause / resume"));
        Hint(_undo, Of("撤回一次", "Undo last join"));
        Hint(_align, Of("微调接缝", "Align seam"));
        Hint(_finish, Of("完成 · F1", "Finish · F1"));
        Hint(_cancel, Of("放弃长图", "Discard page"));
        Hint(_add, Of("采集一帧", "Take a frame"));
        Hint(_select, Of("手选区域", "Pick a region"));
        Hint(_collapse, Of("收起预览", "Collapse"));
        Hint(_previewButton, Of("切换预览大小", "Resize preview"));
        Hint(_toggle, Of("切换预览大小", "Resize preview"));

        void Hint(Control control, string hint)
        {
            HintTip.Set(control, null);
            control.PointerEntered += (_, _) =>
            {
                ClearHint();
                if (_review is not null || _dragging || _isFinishing || _finalSample) return;
                _hintDelay = DispatcherTimer.RunOnce(() =>
                {
                    _hintDelay = null;
                    if (_isClosed || _review is not null || _dragging || _isFinishing || _finalSample || !control.IsPointerOver || !control.IsEffectivelyEnabled) return;
                    _hoverHint = hint;
                    ShowGuide(_dock.Expanded);
                }, TimeSpan.FromMilliseconds(460));
            };
            control.PointerExited += (_, _) => ClearHint();
            control.AddHandler(PointerPressedEvent, (_, _) => ClearHint(), Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        }
    }

    private void ClearHint()
    {
        _hintDelay?.Dispose();
        _hintDelay = null;
        if (_hoverHint is null) return;
        _hoverHint = null;
        ShowGuide(_dock.Expanded);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Everywhere.Interop;

namespace Posyra.Framelet.Ui;

/// <summary>Let the original target receive the click. Never infer a press from a later cursor position.</summary>
internal sealed class PopupDismissal : IDisposable
{
    private readonly Window _owner;
    private readonly Action _dismiss;
    private readonly IDisposable _local;
    private readonly IWindowInputCapture _input;
    private IOverlayInputWatch? _watch;
    private bool _disposed;

    public PopupDismissal(Window owner, Func<bool> isComposing, IOverlayInputWatcher? watcher, Action dismiss, IWindowInputCapture? capture = null)
    {
        _owner = owner;
        _dismiss = dismiss;
        _input = capture ?? new FocusedInput(owner, isComposing);
        _owner.Deactivated += Blur;
        _local = InputElement.PointerPressedEvent.AddClassHandler<Window>(Pressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (watcher?.IsSupported != true) return;
        try
        {
            // System chrome and non-activating panels may not cause a blur. The host
            // hit-tests the actual event's coordinates before queuing this callback.
            _watch = watcher.Watch(Bounds(), () => Dispatcher.UIThread.Post(OutsideInput), static _ => { });
            UpdateBounds();
            owner.PositionChanged += Moved;
            owner.SizeChanged += Resized;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Native observation is optional. Blur and local presses still work.
            _watch?.Dispose();
            _watch = null;
        }
    }

    private PixelRect Bounds()
    {
        var start = _owner.PointToScreen(default);
        var end = _owner.PointToScreen(new Point(_owner.ClientSize.Width, _owner.ClientSize.Height));
        return new PixelRect(start.X, start.Y, Math.Max(1, end.X - start.X), Math.Max(1, end.Y - start.Y));
    }

    private void UpdateBounds() => _watch?.Update(Bounds(), inputCapture: _input);
    private void Moved(object? sender, PixelPointEventArgs e) => UpdateBounds();
    private void Resized(object? sender, SizeChangedEventArgs e) => UpdateBounds();
    private void Blur(object? sender, EventArgs e)
    {
        if (_input is FocusedInput || !_input.IsActive) Dismiss();
    }
    private void Pressed(Window window, PointerPressedEventArgs e)
    {
        if (window != _owner) Dismiss();
    }

    private void OutsideInput()
    {
        if (_disposed || !_owner.IsVisible) return;
        if (_input.IsComposing) UpdateBounds();
        else Dismiss();
    }

    private void Dismiss()
    {
        if (!_disposed && _owner.IsVisible) _dismiss();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner.Deactivated -= Blur;
        _owner.PositionChanged -= Moved;
        _owner.SizeChanged -= Resized;
        _local.Dispose();
        _watch?.Dispose();
        _watch = null;
        if (_input is FocusedInput owned) owned.Dispose();
    }

    // A focusable picker already owns native text input. Advertise its editing
    // lifetime so the host keeps search keys, navigation and internal scrolling local.
    private sealed class FocusedInput(Window owner, Func<bool> composing) : IWindowInputCapture
    {
        private bool _disposed;
        public bool IsActive => !_disposed && owner.IsActive;
        public bool IsComposing => !_disposed && composing();
        public event EventHandler? Lost { add => owner.Deactivated += value; remove => owner.Deactivated -= value; }
        public void Dispose() => _disposed = true;
    }
}

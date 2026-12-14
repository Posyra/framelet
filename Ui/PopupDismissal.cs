using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Posyra.Framelet.Ui;

/// <summary>Observe other windows without taking pointer capture or consuming the user's click.</summary>
internal sealed class PopupDismissal : IDisposable
{
    private readonly Window _owner;
    private readonly IDisposable _local;
    private readonly Func<bool> _isComposing;
    private readonly Func<uint>? _readPresses;
    private readonly Func<PixelPoint?>? _pointer;
    private readonly DispatcherTimer? _sample;
    private uint _last;
    private bool _disposed;

    public PopupDismissal(Window owner, Func<bool> isComposing, Func<uint>? readPresses = null, Func<PixelPoint?>? pointer = null)
    {
        _owner = owner;
        _isComposing = isComposing;
        _readPresses = readPresses;
        _pointer = pointer;
        _owner.Deactivated += Blur;
        _local = InputElement.PointerPressedEvent.AddClassHandler<Window>(Pressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (_readPresses is null || _pointer is null) return;
        // A click on macOS system chrome or a non-activating panel may not cause a
        // deactivation. Only sample aggregate mouse counters while this popup exists.
        _last = _readPresses();
        _sample = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
        _sample.Tick += Sample;
        _sample.Start();
    }

    private void Blur(object? sender, EventArgs e) => Dismiss();

    private void Pressed(Window window, PointerPressedEventArgs e)
    {
        if (window != _owner) { Dismiss(); return; }
        // A drag can move the pointer a long way before the next tick.
        if (_readPresses is not null) _last = _readPresses();
    }

    private void Sample(object? sender, EventArgs e)
    {
        if (_disposed || _readPresses is null) return;
        var now = _readPresses();
        if (now == _last) return;
        _last = now;
        if (_isComposing() || !_owner.IsVisible || _pointer?.Invoke() is not { } screen) return;
        var point = _owner.PointToClient(screen);
        if (!new Rect(_owner.ClientSize).Contains(point)) Dismiss();
    }

    private void Dismiss()
    {
        if (!_disposed && _owner.IsVisible) _owner.Close();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner.Deactivated -= Blur;
        _local.Dispose();
        if (_sample is null) return;
        _sample.Stop();
        _sample.Tick -= Sample;
    }
}

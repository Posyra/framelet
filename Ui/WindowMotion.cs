using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Ui;

/// <summary>One retargetable trajectory for size, screen position and the content being transformed.</summary>
internal sealed class WindowMotion
{
    private readonly Window _window;
    private readonly Motion _motion;
    private readonly DispatcherTimer _fallback = new() { Interval = TimeSpan.FromMilliseconds(36) };
    private readonly Stopwatch _clock = new();
    private Action<double>? _apply;
    private int _duration;
    private int _generation;
    private double _lastFrame;
    public bool Moving => _apply is not null;
    public Size Target { get; private set; }

    public WindowMotion(Window window, Motion motion)
    {
        _window = window;
        _motion = motion;
        // Non-activating or occluded windows can stop receiving compositor frames.
        // Do not strand a reference at an intermediate scale in that case.
        _fallback.Tick += (_, _) => { if (_clock.Elapsed.TotalMilliseconds - _lastFrame >= 30) Tick(); };
        window.Closed += (_, _) => Cancel();
    }

    public void To(double width, double height, PixelPoint position, int duration = 196, Action<double>? content = null)
    {
        Cancel();
        Target = new Size(width, height);
        var origin = _window.Position;
        var w = _window.Width;
        var h = _window.Height;
        void Apply(double p)
        {
            // Always take the exact destination at rest, even on a fractional-DPI screen.
            var x = p == 1 ? position.X : Lerp(origin.X, position.X, p);
            var y = p == 1 ? position.Y : Lerp(origin.Y, position.Y, p);
            _window.Width = p == 1 ? width : Lerp(w, width, p);
            _window.Height = p == 1 ? height : Lerp(h, height, p);
            var point = new PixelPoint(x, y);
            if (_window.Position != point) _window.Position = point;
            content?.Invoke(p);
        }
        if (_motion.Mode != MotionChoice.Full || !_window.IsVisible || !double.IsFinite(w + h) || duration <= 0 ||
            (w == width && h == height && origin == position && content is null))
        {
            Apply(1);
            return;
        }
        _duration = duration;
        _apply = Apply;
        _lastFrame = 0;
        _clock.Restart();
        _fallback.Start();
        var generation = _generation;
        _window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan time)
        {
            if (_generation != generation || !Moving) return;
            Tick();
            if (_generation == generation && Moving) _window.RequestAnimationFrame(Frame);
        }
    }

    private static int Lerp(double a, double b, double p) => (int)Math.Round(a + (b - a) * p);

    private void Tick()
    {
        if (_apply is not { } apply) return;
        _lastFrame = _clock.Elapsed.TotalMilliseconds;
        if (_lastFrame >= _duration || !_window.IsVisible) { Complete(); return; }
        var t = 1 - _lastFrame / _duration;
        apply(1 - t * t * t);
    }

    public void Complete()
    {
        var apply = _apply;
        Cancel();
        apply?.Invoke(1);
    }

    public void Cancel()
    {
        _generation++;
        _apply = null;
        _clock.Stop();
        _fallback.Stop();
    }
}

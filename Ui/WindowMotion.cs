using Avalonia;
using Avalonia.Controls;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Ui;

/// <summary>One retargetable trajectory for size, screen position and the content being transformed.</summary>
internal sealed class WindowMotion
{
    private readonly Window _window;
    private readonly Motion _motion;
    private readonly FrameClock _clock;
    public bool Moving => _clock.Moving;
    public Size Target { get; private set; }

    public WindowMotion(Window window, Motion motion)
    {
        _window = window;
        _motion = motion;
        _clock = new FrameClock(window);
        window.Closed += (_, _) => _clock.Cancel();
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
            var nextWidth = p == 1 ? width : Lerp(w, width, p);
            var nextHeight = p == 1 ? height : Lerp(h, height, p);
            content?.Invoke(p);
            if (_window.Width != nextWidth) _window.Width = nextWidth;
            if (_window.Height != nextHeight) _window.Height = nextHeight;
            var point = new PixelPoint(x, y);
            if (_window.Position != point) _window.Position = point;
        }
        if (_motion.Mode != MotionChoice.Full || !_window.IsVisible || !double.IsFinite(w + h) || duration <= 0 ||
            (w == width && h == height && origin == position && content is null))
        {
            Apply(1);
            return;
        }
        _clock.Start(duration, Apply);
    }

    private static int Lerp(double a, double b, double p) => (int)Math.Round(a + (b - a) * p);

    public void Complete() => _clock.Complete();
    public void Cancel() => _clock.Cancel();
}

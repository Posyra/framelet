using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Posyra.Framelet.Ui;

/// <summary>Interpolates model-backed drawing properties on the compositor clock with a bounded fallback.</summary>
internal sealed class FrameClock
{
    private readonly Control _anchor;
    private readonly Motion? _movement;
    private readonly DispatcherTimer _fallback = new() { Interval = TimeSpan.FromMilliseconds(36) };
    private readonly Stopwatch _clock = new();
    private Action<double>? _apply;
    private int _duration;
    private int _generation;
    private double _lastFrame;
    public bool Moving => _apply is not null;

    public FrameClock(Control anchor, Motion? movement = null)
    {
        _anchor = anchor;
        _movement = movement;
        // Non-activating or occluded windows can stop receiving compositor frames.
        // Do not strand a reference at an intermediate scale in that case.
        _fallback.Tick += (_, _) => { if (_clock.Elapsed.TotalMilliseconds - _lastFrame >= 30) Tick(); };
    }

    public void Start(int duration, Action<double> step)
    {
        Cancel();
        if (duration <= 0 || _movement?.CanMove(_anchor) == false || TopLevel.GetTopLevel(_anchor) is not Window { IsVisible: true } window)
        {
            step(1);
            return;
        }
        _duration = duration;
        _apply = step;
        _lastFrame = 0;
        _clock.Restart();
        _fallback.Start();
        var generation = _generation;
        window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan time)
        {
            if (_generation != generation || !Moving) return;
            Tick();
            if (_generation == generation && Moving) window.RequestAnimationFrame(Frame);
        }
    }

    private void Tick()
    {
        if (_apply is not { } apply) return;
        _lastFrame = _clock.Elapsed.TotalMilliseconds;
        if (_lastFrame >= _duration || !_anchor.IsEffectivelyVisible || _movement?.CanMove(_anchor) == false) { Complete(); return; }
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

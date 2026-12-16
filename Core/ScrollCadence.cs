namespace Posyra.Framelet.Core;

/// <summary>A single reader, with a short burst during the first wheel flick and momentum.</summary>
internal sealed class ScrollCadence(int interval, bool adaptive)
{
    // A deliberately long interval is often used for slides or a slow remote desktop.
    private int _burst = adaptive && interval <= 520 ? 3 : 0;
    private int _target = Math.Clamp(interval / 3, 80, 125);

    public int Initial => _burst > 0 ? _target : interval;

    public int Advance(JoinState? state, int distance, int height, int misses)
    {
        if (!adaptive) return interval;
        if (misses > 7) return Math.Clamp(interval, 260, 520);
        if (misses > 0) return Math.Min(interval, 110);
        if (state == JoinState.Added && height > 0)
        {
            // Start tracking with the first movement rather than waiting until a
            // fifth of a viewport has already disappeared. Ignore single-pixel jitter.
            var ratio = Math.Abs((double)distance) / height;
            if (ratio >= .02)
            {
                var desired = ratio switch { >= .42 => 62, >= .18 => 82, >= .09 => 105, _ => 138 };
                _target = Math.Min(interval, _burst > 0 ? Math.Min(desired, _target + 16) : desired);
                _burst = ratio >= .18 ? 6 : 4;
            }
        }
        if (_burst <= 0) return interval;
        _burst--;
        if (state == JoinState.Unchanged && _burst <= 2) _target = Math.Min(interval, _target + 55);
        return _target;
    }
}

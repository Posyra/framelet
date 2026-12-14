using SkiaSharp;

namespace Posyra.Framelet.Core;

internal enum JoinState { Added, Unchanged, Uncertain, Limit, Resized, Reversed }

/// <summary>
/// Keep finalized strips and a live tail. At each seam discard the old viewport's obscured edge and
/// take the clear pixels from the next frame. Only the last frame contributes its fixed trailing UI.
/// </summary>
internal sealed class ScrollJoiner : IDisposable
{
    public int Width => _previous.Width;
    public int Height { get; private set; }
    public int Count { get; private set; } = 1;
    public int Direction { get; private set; }
    public int Confidence { get; private set; }
    public int LastShift { get; private set; }
    public int OriginalOffset => Direction < 0 ? Height - _previous.Height : 0;
    public bool CanUndo => _undo is not null;
    private readonly List<SKBitmap> _strips = [];
    private readonly int _limit;
    private SKBitmap _previous;
    private int _cut;
    private UndoState? _undo;
    private sealed record UndoState(SKBitmap Previous, int Cut, int Strips, int Direction, int Height, int LastShift, int Confidence);

    public ScrollJoiner(SKBitmap first, int limit)
    {
        Pixels.Validate(first.Width, first.Height);
        _previous = first;
        _limit = limit;
        Height = first.Height;
    }

    public SKImage Reference() => SKImage.FromBitmap(_previous);

    public JoinState Append(SKBitmap next, CancellationToken token = default, int? manualShift = null)
    {
        token.ThrowIfCancellationRequested();
        if (Count >= _limit) return JoinState.Limit;
        if (next.Width != Width || next.Height != _previous.Height || next.ColorType != SKColorType.Bgra8888 ||
            next.ColorType != _previous.ColorType || _previous.RowBytes != next.RowBytes) return JoinState.Resized;
        var h = next.Height;
        if (manualShift is { } forced && (forced < -h || forced > h || forced == 0)) return JoinState.Uncertain;
        var measured = manualShift is { } amount ? new ScrollMatch(amount, (h - amount) / 2, 0) :
            ScrollAlignment.Measure(_previous, next, token);
        if (measured is not { } match) return JoinState.Uncertain;
        var direction = Math.Sign(match.Shift);
        var advance = Math.Abs(match.Shift);
        if (advance == 0) return JoinState.Unchanged;
        if (Direction != 0 && Direction != direction) return JoinState.Reversed;
        if (Height + advance > Pixels.MaxEdge || (long)Width * (Height + advance) > Pixels.MaxPixels) return JoinState.Limit;
        var nextCut = direction > 0 ? match.Seam : h - match.Seam;
        var end = Math.Clamp(nextCut + advance, Math.Max(_cut, advance), h);
        token.ThrowIfCancellationRequested();
        var copy = next.Copy();
        try
        {
            copy.SetImmutable();
            var state = new UndoState(_previous, _cut, _strips.Count, Direction, Height, LastShift, Confidence);
            if (end > _cut)
            {
                var top = direction > 0 ? _cut : h - end;
                using var image = SKImage.FromBitmap(_previous);
                _strips.Add(Renderer.Flatten(image, new(new(0, top, Width, end - _cut), [])));
            }
            _undo?.Previous.Dispose();
            _undo = state;
            _previous = copy;
            Direction = direction;
            LastShift = match.Shift;
            Confidence = match.Confidence;
            _cut = end - advance;
            Height += advance;
            Count++;
            return JoinState.Added;
        }
        catch { copy.Dispose(); throw; }
    }

    public bool Undo()
    {
        if (_undo is not { } previous) return false;
        if (_strips.Count > previous.Strips)
        {
            _strips[^1].Dispose();
            _strips.RemoveAt(_strips.Count - 1);
        }
        _previous.Dispose();
        (_previous, _cut, Direction, Height, LastShift, Confidence) =
            (previous.Previous, previous.Cut, previous.Direction, previous.Height, previous.LastShift, previous.Confidence);
        Count--;
        _undo = null;
        return true;
    }

    public SKBitmap Finish()
    {
        var result = Pixels.New(Width, Height);
        try
        {
            using (var canvas = new SKCanvas(result))
            {
                var y = Direction < 0 ? Height : 0;
                foreach (var strip in _strips)
                {
                    if (Direction < 0) y -= strip.Height;
                    canvas.DrawBitmap(strip, 0, y, Pixels.Sharp);
                    if (Direction >= 0) y += strip.Height;
                }
                var tail = _previous.Height - _cut;
                var origin = Direction < 0 ? 0 : _cut;
                canvas.DrawBitmap(_previous, SKRect.Create(0, origin, Width, tail),
                    SKRect.Create(0, Direction < 0 ? 0 : y, Width, tail), Pixels.Sharp);
            }
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public void Dispose()
    {
        _undo?.Previous.Dispose();
        _undo = null;
        _previous.Dispose();
        foreach (var part in _strips) part.Dispose();
        _strips.Clear();
    }
}

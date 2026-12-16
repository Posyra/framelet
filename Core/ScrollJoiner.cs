using SkiaSharp;

namespace Posyra.Framelet.Core;

internal enum JoinState { Added, Unchanged, Uncertain, Resized, Reversed, Obstructed, MovePanel }

internal sealed record ScrollSnapshot(SKBitmap Overview, SKBitmap? Detail) : IDisposable
{
    public void Dispose() { Overview.Dispose(); Detail?.Dispose(); }
}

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
    private readonly List<ScrollStrip> _strips = [];
    internal int RetainedStrips => _strips.Count;
    public bool HasFixedSides => _sides.Active;
    private FileStream? _archive;
    private int _archived;
    private readonly bool _fillSides;
    private readonly SKBitmap _original;
    private ScrollField _field;
    private ScrollSides _sides;
    private SKBitmap _previous;
    private int _cut;
    private Box _obstruction;
    private UndoState? _undo;
    private sealed record UndoState(SKBitmap Previous, int Cut, int Strips, int Direction, int Height, int LastShift, int Confidence, ScrollField Field, ScrollSides Sides, Box Obstruction);

    public ScrollJoiner(SKBitmap first, bool fillSides = true)
    {
        CaptureSurface.ValidateSample(first.Width, first.Height);
        if (first.ColorType != SKColorType.Bgra8888 || first.RowBytes != first.Width * 4)
            throw new InvalidDataException("Expected a tightly packed screen sample.");
        first.SetImmutable();
        _original = _previous = first;
        _fillSides = fillSides;
        Height = first.Height;
    }

    public SKImage Reference() => SKImage.FromBitmap(_previous);
    public SKImage BeforeLast() => SKImage.FromBitmap((_undo ?? throw new InvalidOperationException()).Previous);
    public int EarlierDirection => _undo?.Direction ?? 0;

    // The last accepted pair is already retained for undo. Reuse it for non-destructive
    // correction rather than capturing a third frame or rerunning alignment on the UI thread.
    public JoinState CorrectLast(int shift, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var h = _previous.Height;
        if (_undo is not { } before || shift < -h || shift > h || shift == 0) return JoinState.Uncertain;
        if (before.Direction != 0 && Math.Sign(shift) != before.Direction) return JoinState.Reversed;
        var advance = Math.Abs(shift);
        if (CoveredRows(_obstruction, shift) > h - advance) return JoinState.Obstructed;
        Commit(before, ScrollAlignment.Manual(before.Previous, _previous, shift, token), _previous, token, _obstruction);
        return JoinState.Added;
    }

    // A compositor without native exclusion can still record a full-screen page.
    // Ignore the panel while voting, and keep its entire band on the OLD side of
    // the seam. Placeholder pixels are never allowed to become output pixels.
    public SKBitmap MaskPanel(SKBitmap next, Box panel)
    {
        var result = next.Copy();
        var box = panel.Intersect(new(0, 0, next.Width, next.Height)).Intersect(new(0, 0, Width, _previous.Height));
        if (box.HasArea)
            for (var y = box.Y; y < box.Bottom; y++)
                _previous.GetPixelSpan(box.X, y)[..(box.Width * 4)].CopyTo(result.GetPixelSpan(box.X, y));
        result.SetImmutable();
        return result;
    }

    private int CoveredRows(Box panel, int shift) => !panel.HasArea ? 0 : shift > 0 ? panel.Bottom : _previous.Height - panel.Y;

    public JoinState Append(SKBitmap next, CancellationToken token = default, int? manualShift = null, Box obstruction = default)
    {
        token.ThrowIfCancellationRequested();
        if (next.Width != Width || next.Height != _previous.Height || next.ColorType != SKColorType.Bgra8888 ||
            next.ColorType != _previous.ColorType || _previous.RowBytes != next.RowBytes) return JoinState.Resized;
        var h = next.Height;
        if (manualShift is { } forced && (forced < -h || forced > h || forced == 0)) return JoinState.Uncertain;
        using var masked = obstruction.HasArea ? MaskPanel(next, obstruction) : null;
        next = masked ?? next;
        var measured = manualShift is { } amount ? ScrollAlignment.Manual(_previous, next, amount, token) :
            ScrollAlignment.Measure(_previous, next, token);
        if (measured is not { } match) return JoinState.Uncertain;
        var direction = Math.Sign(match.Shift);
        var advance = Math.Abs(match.Shift);
        if (advance == 0) return JoinState.Unchanged;
        if (Direction != 0 && Direction != direction) return JoinState.Reversed;
        if (obstruction.HasArea && (direction < 0) == (obstruction.Center.Y < h * .5f)) return JoinState.MovePanel;
        if (CoveredRows(obstruction, match.Shift) > h - advance) return JoinState.Obstructed;
        token.ThrowIfCancellationRequested();
        // A native sample has one immutable, tightly packed owner. Retain its
        // pixel reference rather than duplicating the entire display per tick.
        var copy = next.IsImmutable ? CaptureSurface.Rows(next, 0, next.Height) : next.Copy();
        try
        {
            copy.SetImmutable();
            CompactFrozenStrips(token);
            ArchiveFrozenStrips(token);
            var state = new UndoState(_previous, _cut, _strips.Count, Direction, Height, LastShift, Confidence, _field, _sides, _obstruction);
            Commit(state, match, copy, token, obstruction);
            if (_undo?.Previous != _original) _undo?.Previous.Dispose();
            _undo = state;
            Count++;
            return JoinState.Added;
        }
        catch { copy.Dispose(); throw; }
    }

    private void ArchiveFrozenStrips(CancellationToken token)
    {
        if (_undo is null || !CaptureSurface.PreferMapping(Width, Height)) return;
        // Keep the adjustable seam and its predecessor in memory. Only immutable
        // prefix strips enter the private append-only file, in capture order.
        var end = _undo.Strips;
        while (end > _archived && _strips[end - 1].Height <= 64 && _undo.Strips - end < 15) end--;
        while (_archived < end)
        {
            token.ThrowIfCancellationRequested();
            _strips[_archived].Archive(_archive ??= CaptureSurface.Temporary(), Height);
            _archived++;
        }
    }

    // Retain a single editable seam. Coalesce tiny, already committed steps into
    // bounded raster blocks so live previews do not draw one bitmap per scroll tick.
    private void CompactFrozenStrips(CancellationToken token)
    {
        const int batch = 16;
        if (_undo is not { Strips: >= batch } undo) return;
        var start = undo.Strips - batch;
        if (start < _archived) return;
        var rows = 0;
        for (var i = start; i < undo.Strips; i++)
        {
            if (_strips[i].Height > 64) return;
            rows += _strips[i].Height;
        }
        if ((long)rows * Width > 2_000_000) return;
        var merged = CaptureSurface.Create(Width, rows);
        ScrollStrip compacted;
        try
        {
            var target = merged.GetPixelSpan();
            for (var n = 0; n < batch; n++)
            {
                token.ThrowIfCancellationRequested();
                var source = _strips[Direction > 0 ? start + n : undo.Strips - n - 1];
                source.CopyTo(target);
                target = target[(source.Height * merged.RowBytes)..];
            }
            compacted = new ScrollStrip(merged);
        }
        catch { merged.Dispose(); throw; }
        _undo = undo with { Strips = start + 1 };
        for (var i = start; i < undo.Strips; i++) _strips[i].Dispose();
        _strips[start] = compacted;
        _strips.RemoveRange(start + 1, batch - 1);
    }

    private void Commit(UndoState before, ScrollMatch match, SKBitmap next, CancellationToken token, Box obstruction)
    {
        var h = before.Previous.Height;
        var field = match.Field;
        if (_fillSides && field.Width == 0) field = ScrollField.Scan(before.Previous, next, token);
        if (_fillSides) field = field.IncludeAlignedEdges(before.Previous, next, match.Shift, token);
        // A later frame may reveal wider lines, an inline image or an additional column.
        // Never paint over an area already observed to contain real moving content.
        field = before.Field.Include(field);
        var sides = !_fillSides ? default : field == before.Field ? before.Sides : ScrollSides.Detect(_original, field, Math.Abs(match.Shift), token);
        var direction = Math.Sign(match.Shift);
        var advance = Math.Abs(match.Shift);
        var nextCut = Math.Max(CoveredRows(obstruction, match.Shift), direction > 0 ? match.Seam : h - match.Seam);
        var end = Math.Clamp(nextCut + advance, Math.Max(before.Cut, advance), h);
        var height = checked(before.Height + advance);
        ScrollStrip? replacement = null;
        if (end > before.Cut)
        {
            var top = direction > 0 ? before.Cut : h - end;
            var rows = end - before.Cut;
            var pixels = CaptureSurface.Create(Width, rows);
            try
            {
                using var selected = CaptureSurface.Rows(before.Previous, top, rows);
                selected.GetPixelSpan().CopyTo(pixels.GetPixelSpan());
                replacement = new ScrollStrip(pixels);
            }
            catch { pixels.Dispose(); throw; }
        }
        // Do not release the old strip until the new one is completely materialized.
        if (token.IsCancellationRequested) { replacement?.Dispose(); token.ThrowIfCancellationRequested(); }
        DropAfter(before);
        if (replacement is not null) _strips.Add(replacement);
        _previous = next;
        _obstruction = obstruction;
        _field = field;
        _sides = sides;
        Direction = direction;
        LastShift = match.Shift;
        Confidence = match.Confidence;
        _cut = end - advance;
        Height = height;
    }

    private void DropAfter(UndoState previous)
    {
        if (_strips.Count <= previous.Strips) return;
        _strips[^1].Dispose();
        _strips.RemoveAt(_strips.Count - 1);
    }

    public bool Undo()
    {
        if (_undo is not { } previous) return false;
        DropAfter(previous);
        _previous.Dispose();
        (_previous, _cut, Direction, Height, LastShift, Confidence) =
            (previous.Previous, previous.Cut, previous.Direction, previous.Height, previous.LastShift, previous.Confidence);
        _field = previous.Field;
        _sides = previous.Sides;
        _obstruction = previous.Obstruction;
        Count--;
        _undo = null;
        return true;
    }

    public SKBitmap Finish(CancellationToken token = default, Action<int>? onProgress = null)
    {
        token.ThrowIfCancellationRequested();
        var mapped = CaptureSurface.PreferMapping(Width, Height);
        using var backing = mapped ? CaptureSurface.Temporary(4L * Width * Height) : null;
        var result = mapped ? null : CaptureSurface.Create(Width, Height);
        var y = 0;
        try
        {
            using var live = CaptureSurface.Rows(_previous, Direction < 0 ? 0 : _cut, _previous.Height - _cut);
            if (Direction < 0) Write(live.Height, null, live);
            for (var n = 0; n < _strips.Count; n++)
            {
                var part = _strips[Direction < 0 ? _strips.Count - n - 1 : n];
                Write(part.Height, part, null);
            }
            if (Direction >= 0) Write(live.Height, null, live);
            if (y != Height) throw new InvalidDataException("Incomplete scroll page.");
            result ??= CaptureSurface.Map(backing!, Width, Height);
            result.SetImmutable();
            return result;
        }
        catch { result?.Dispose(); throw; }

        // Emit in page order. Do not fault an entire multi-gigabyte destination
        // into memory just to copy the source. A tile is never bigger than a frame.
        void Write(int rows, ScrollStrip? part, SKBitmap? tail)
        {
            token.ThrowIfCancellationRequested();
            using var tile = result is null ? CaptureSurface.Create(Width, rows) : CaptureSurface.Rows(result, y, rows);
            if (part is not null) part.CopyTo(tile.GetPixelSpan());
            else tail!.GetPixelSpan().CopyTo(tile.GetPixelSpan());
            if (_sides.Active)
            {
                using var canvas = new SKCanvas(tile);
                canvas.Translate(0, -y);
                _sides.Paint(canvas, _original, Height - _original.Height);
            }
            backing?.Write(tile.GetPixelSpan());
            y += rows;
            onProgress?.Invoke((int)(y * 100L / Height));
        }
    }

    // The live page and the moving edge cost only their displayed resolution.
    public SKBitmap Thumbnail(int maxWidth, int maxHeight)
    {
        if (maxWidth < 1 || maxHeight < 1) throw new ArgumentOutOfRangeException(nameof(maxWidth));
        var scale = Math.Min(1, Math.Min(maxWidth / (double)Width, maxHeight / (double)Height));
        return Draw(Math.Max(1, (int)Math.Round(Width * scale)), Math.Max(1, (int)Math.Round(Height * scale)));
    }

    public ScrollSnapshot Preview()
    {
        var overview = Thumbnail(476, 512);
        try
        {
            // At 32,000 rows the overview can be fewer than ten pixels wide. Render
            // the advancing edge separately, directly from the source, for legible detail.
            var w = Math.Min(432, Width);
            if (Height * 2L < Width * 3L || overview.Width >= w) return new(overview, null);
            var span = Math.Min(Height, (Width * 3 + 1) / 2);
            var h = (int)Math.Ceiling(span * (double)w / Width);
            var detail = Draw(w, h, Direction < 0 ? 0 : Height - span, span);
            return new(overview, detail);
        }
        catch { overview.Dispose(); throw; }
    }

    private void Reduce(SKBitmap result, int top, int rows)
    {
        var grid = new PreviewGrid(new(Width, rows), result);
        var tail = _previous.Height - _cut;
        if (Direction < 0)
        {
            if (top < tail) grid.Add(_previous, top, Math.Min(rows, tail - top));
            var y = tail;
            for (var i = _strips.Count - 1; i >= 0 && y < top + rows; i--)
            {
                _strips[i].Sample(grid, y, top, top + rows);
                y += _strips[i].Height;
            }
        }
        else
        {
            var y = 0;
            foreach (var strip in _strips)
            {
                strip.Sample(grid, y, top, top + rows);
                y += strip.Height;
            }
            var start = Math.Max(y, top);
            if (start < top + rows) grid.Add(_previous, _cut + (start - y), top + rows - start);
        }
    }

    private SKBitmap Draw(int width, int height, int top = 0, int rows = 0)
    {
        var result = CaptureSurface.Create(width, height);
        try
        {
            if (rows == 0) rows = Height;
            // For very large pages use archived overview proxies to avoid paging
            // in old screenfuls on every tick. The export always uses source rows.
            var reduced = _archived == 0 && (width < Width || height < rows);
            if (reduced) Reduce(result, top, rows);
            using (var canvas = new SKCanvas(result))
            {
                canvas.Scale(width / (float)Width, height / (float)rows);
                if (top != 0) canvas.Translate(0, -top);
                if (!reduced)
                {
                    canvas.Clear(SKColors.Transparent);
                    var sampling = width == Width && height == rows ? Pixels.Sharp : Pixels.Smooth;
                    var y = Direction < 0 ? Height : 0;
                    foreach (var strip in _strips)
                    {
                        if (Direction < 0) y -= strip.Height;
                        if (y < top + rows && y + strip.Height > top) strip.Paint(canvas, y, rows == Height && width < Width && width <= 476);
                        if (Direction >= 0) y += strip.Height;
                    }
                    var tail = _previous.Height - _cut;
                    var origin = Direction < 0 ? 0 : _cut;
                    canvas.DrawBitmap(_previous, SKRect.Create(0, origin, Width, tail),
                        SKRect.Create(0, Direction < 0 ? 0 : y, Width, tail), sampling);
                }
                _sides.Paint(canvas, _original, Height - _original.Height, width < Width || height < rows);
            }
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public void Dispose()
    {
        if (_undo?.Previous != _original) _undo?.Previous.Dispose();
        _undo = null;
        if (_previous != _original) _previous.Dispose();
        _original.Dispose();
        foreach (var part in _strips) part.Dispose();
        _strips.Clear();
        _archive?.Dispose();
        _archive = null;
    }
}

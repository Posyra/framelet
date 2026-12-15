using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Views;

/// <summary>
/// A small, per-editor pyramid of visible tiles. No giant texture, no dependence
/// on the GPU's maximum texture height, and no viewport-wide readback on zoom.
/// </summary>
internal sealed class PageTiles : IDisposable
{
    private const int Edge = 512;
    private const int Capacity = 64;
    private readonly record struct Key(int X, int Y, int Step);
    private sealed record Tile(Key Key, SKImage Image, SKRect Destination);
    private readonly Dictionary<Key, LinkedListNode<Tile>> _tiles = [];
    private readonly LinkedList<Tile> _usage = [];
    private readonly Lock _gate = new();
    private bool _closed;

    public void Paint(SKCanvas canvas, SKImage image, SKSamplingOptions sampling)
    {
        var visible = canvas.LocalClipBounds;
        var scale = Math.Max(Math.Abs(canvas.TotalMatrix.ScaleX), Math.Abs(canvas.TotalMatrix.ScaleY));
        if (scale <= 0 || visible.Right <= 0 || visible.Bottom <= 0 || visible.Top >= image.Height || visible.Left >= image.Width) return;
        var step = 1;
        while (step < 1 << 21 && scale * step < .5f) step *= 2;
        var span = Edge * step;
        var left = Math.Max(0, (int)visible.Left / span * span);
        var top = Math.Max(0, (int)visible.Top / span * span);
        var right = Math.Min((double)image.Width, visible.Right);
        var bottom = Math.Min((double)image.Height, visible.Bottom);
        lock (_gate)
        {
            if (_closed) return;
            for (var y = (long)top; y < bottom; y += span)
            for (var x = (long)left; x < right; x += span)
            {
                var key = new Key((int)x, (int)y, step);
                var w = (int)Math.Min(span, image.Width - x);
                var h = (int)Math.Min(span, image.Height - y);
                var tile = Resolve(image, key, w, h);
                // Each tile includes its neighbors' outer samples. A hard shared
                // edge prevents both transparent seams and double alpha blending.
                using var clip = new SKAutoCanvasRestore(canvas);
                canvas.ClipRect(SKRect.Create(x, y, w, h));
                canvas.DrawImage(tile.Image, tile.Destination, sampling);
            }
        }
    }

    private Tile Resolve(SKImage image, Key key, int width, int height)
    {
        if (_tiles.TryGetValue(key, out var known))
        {
            _usage.Remove(known);
            _usage.AddFirst(known);
            return known.Value;
        }
        var halo = key.Step;
        var rect = new SKRectI(Math.Max(0, key.X - halo), Math.Max(0, key.Y - halo),
            (int)Math.Min((long)key.X + width + halo, image.Width), (int)Math.Min((long)key.Y + height + halo, image.Height));
        var source = image.Subset(rect) ?? throw new InvalidDataException("Invalid viewport tile.");
        SKImage pixels;
        if (key.Step == 1) pixels = source;
        else
        {
            using (source)
            {
                var w = Math.Max(1, (int)Math.Round(source.Width / (double)key.Step));
                var h = Math.Max(1, (int)Math.Round(source.Height / (double)key.Step));
                using var reduced = Pixels.New(w, h);
                using var canvas = new SKCanvas(reduced);
                canvas.Clear(SKColors.Transparent);
                if (key.Step >= 4)
                {
                    // Average more than a single pair of rows in a distant overview
                    // so hairlines and small glyphs do not alternate on wheel ticks.
                    var factor = key.Step >= 16 ? 4 : 2;
                    using var middle = Pixels.New(w * factor, h * factor);
                    using (var down = new SKCanvas(middle))
                    {
                        down.Clear(SKColors.Transparent);
                        down.DrawImage(source, SKRect.Create(middle.Width, middle.Height), Pixels.Smooth);
                    }
                    canvas.DrawBitmap(middle, SKRect.Create(w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
                }
                else canvas.DrawImage(source, SKRect.Create(w, h), Pixels.Smooth);
                reduced.SetImmutable();
                pixels = SKImage.FromBitmap(reduced);
            }
        }
        var tile = new Tile(key, pixels, new(rect.Left, rect.Top, rect.Right, rect.Bottom));
        _tiles.Add(key, _usage.AddFirst(tile));
        if (_tiles.Count > Capacity && _usage.Last is { } last)
        {
            _usage.RemoveLast();
            _tiles.Remove(last.Value.Key);
            last.Value.Image.Dispose();
        }
        return tile;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
            foreach (var tile in _usage) tile.Image.Dispose();
            _tiles.Clear();
            _usage.Clear();
        }
    }
}

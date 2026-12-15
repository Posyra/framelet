using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Ui;

namespace Posyra.Framelet.Views;

/// <summary>One opaque page, with a sliding reading window that follows the newest content.</summary>
internal sealed class ScrollPreview(Kit kit) : Control, IDisposable
{
    private readonly Pen _edge = new(Kit.Brush(kit.IsDark ? "#38FFFFFF" : "#18213349"), 1);
    private readonly Pen _focus = new(kit.Solid, 1.65);
    private sealed class PreviewImage : IDisposable
    {
        public Bitmap Overview { get; }
        public Bitmap? Detail { get; }
        public PreviewImage(ScrollSnapshot source)
        {
            Overview = Pixels.ToAvalonia(source.Overview);
            try { if (source.Detail is { } detail) Detail = Pixels.ToAvalonia(detail); }
            catch { Overview.Dispose(); throw; }
        }
        public void Dispose() { Overview.Dispose(); Detail?.Dispose(); }
    }

    private PreviewImage? _image;
    private double _travel;
    private int _height, _direction;
    private FrameClock? _clock;
    public PixelSize PixelSize => _image?.Overview.PixelSize ?? default;
    internal PixelSize DetailSize => _image?.Detail?.PixelSize ?? default;
    public int Pages { get; private set; }

    public void Update(ScrollSnapshot source, int count, int shift, int height)
    {
        var current = new PreviewImage(source);
        _clock?.Cancel();
        _image?.Dispose();
        _image = current;
        // Draw a single fully opaque sample at every point in the transition. Only
        // the source rectangle moves. Rapid updates inherit unfinished travel.
        var travel = height > _height && Pages > 0 && _direction == Math.Sign(shift) ? height - _height + _travel : 0;
        _height = height;
        _direction = Math.Sign(shift);
        Pages = count;
        if (travel <= 0 || !IsEffectivelyVisible || kit.Motion.Mode != Services.MotionChoice.Full) Tick(1);
        else
        {
            Tick(0);
            (_clock ??= new FrameClock(this)).Start(142, Tick);
        }
        void Tick(double progress)
        {
            _travel = travel * (1 - progress);
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_image is null || Bounds.Width < 14 || Bounds.Height < 10) return;
        var bounds = new Rect(Bounds.Size).Deflate(1);
        var page = _image.Overview;
        var fit = Math.Min(bounds.Width / page.Size.Width, bounds.Height / page.Size.Height);
        var width = Math.Max(1, page.Size.Width * fit);
        var height = Math.Max(1, page.Size.Height * fit);
        var small = bounds.Width < 140;
        var split = width <= bounds.Width * .5;
        if (!split)
        {
            var box = new Rect((Bounds.Width - width) / 2, (Bounds.Height - height) / 2, width, height);
            Paint(context, page, new Rect(page.Size), box, small ? 4 : 7);
            return;
        }
        // The whole page remains visible beside a readable, full-resolution crop of
        // its advancing edge. In mini mode even a very tall receipt keeps a locator.
        width = Math.Clamp(width, small ? 4 : 9, bounds.Width * .42);
        var map = new Rect(bounds.Left, bounds.Top, width, height);
        var gap = small ? 3 : 7;
        var detail = new Rect(map.Right + gap, bounds.Top, bounds.Width - width - gap, bounds.Height);
        if (detail.Width < 1) return;
        var edge = _image.Detail ?? page;
        var rows = Math.Min(edge.Size.Height, edge.Size.Width * detail.Height / detail.Width);
        var scale = edge.Size.Width / page.Size.Width;
        var offset = Math.Min(Math.Min(rows * .45, edge.Size.Height - rows), _travel / _height * page.Size.Height * scale);
        var y = _direction < 0 ? offset : edge.Size.Height - rows - offset;
        Paint(context, edge, new Rect(0, y, edge.Size.Width, rows), detail, small ? 5 : 8);
        Paint(context, page, new Rect(page.Size), map, Math.Min(5, width / 4));
        var factor = map.Height / (page.Size.Height * scale);
        var span = Math.Min(map.Height, Math.Max(small ? 3 : 6, rows * factor));
        var start = _direction < 0 ? map.Top + offset * factor : map.Bottom - span - offset * factor;
        var viewport = new Rect(map.X, Math.Clamp(start, map.Top, map.Bottom - span), width, span);
        context.DrawRectangle(null, _focus, viewport, 2, 2);
    }

    private void Paint(DrawingContext context, Bitmap image, Rect source, Rect destination, double radius)
    {
        using var clip = context.PushClip(new RoundedRect(destination, radius));
        context.DrawImage(image, source, destination);
        context.DrawRectangle(null, _edge, destination, radius, radius);
    }

    public void Dispose()
    {
        _clock?.Cancel();
        _image?.Dispose();
        _image = null;
    }
}

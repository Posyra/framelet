using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Ui;

namespace Posyra.Framelet.Views;

/// <summary>Full page and a detail of the moving edge when the page becomes tall.</summary>
internal sealed class ScrollPreview(Kit kit) : Control, IDisposable
{
    private readonly Pen _border = new(kit.Line, 1);
    private readonly Pen _accent = new(kit.Solid, 1.5);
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
    private PreviewImage? _previous;
    private double _step;
    private int _direction;
    private double _progress = 1;
    private FrameClock? _clock;
    public PixelSize PixelSize => _image?.Overview.PixelSize ?? default;
    internal PixelSize DetailSize => _image?.Detail?.PixelSize ?? default;
    public int Pages { get; private set; }

    public void Update(ScrollSnapshot source, int count, int shift, int height)
    {
        var current = new PreviewImage(source);
        _clock?.Cancel();
        _previous?.Dispose();
        _previous = _image;
        _image = current;
        Pages = count;
        _step = Math.Abs(shift) / (double)height;
        _direction = Math.Sign(shift);
        _progress = 0;
        if (_previous is null || !IsEffectivelyVisible || kit.Motion.Mode == Services.MotionChoice.Off) Tick(1);
        else (_clock ??= new FrameClock(this)).Start(kit.Motion.Mode == Services.MotionChoice.Full ? 196 : 82, Tick);
    }

    private void Tick(double progress)
    {
        _progress = progress;
        if (progress >= 1) { _previous?.Dispose(); _previous = null; }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_image is null || Bounds.Width <= 2 || Bounds.Height <= 2) return;
        var area = new Rect(Bounds.Size);
        using var clip = context.PushClip(area);
        if (_previous is not null)
        {
            using var old = context.PushOpacity(1 - _progress);
            Paint(context, _previous, area, false);
        }
        using var opacity = context.PushOpacity(_progress);
        Paint(context, _image, area, true);
    }

    private void Paint(DrawingContext context, PreviewImage page, Rect bounds, bool latest)
    {
        var image = page.Overview;
        var full = new Rect(image.Size);
        var scale = Math.Min(bounds.Width / full.Width, bounds.Height / full.Height);
        var w = Math.Max(1, full.Width * scale);
        var h = Math.Max(1, full.Height * scale);
        var detail = bounds.Width >= 170 && w < bounds.Width * .48;
        var box = new Rect(detail ? 1 : (bounds.Width - w) / 2, (bounds.Height - h) / 2, w, h);
        context.DrawImage(image, full, box);
        context.DrawRectangle(null, _border, box);
        if (detail)
        {
            var right = new Rect(box.Right + 10, 0, bounds.Width - box.Right - 11, bounds.Height);
            var sourceHeight = Math.Min(full.Height, full.Width * right.Height / right.Width);
            var edge = page.Detail ?? image;
            var crop = Math.Min(edge.Size.Height, edge.Size.Width * right.Height / right.Width);
            context.DrawImage(edge, new Rect(0, _direction < 0 ? 0 : edge.Size.Height - crop, edge.Size.Width, crop), right);
            context.DrawRectangle(null, _border, right);
            var lineHeight = Math.Min(box.Height, Math.Max(2, sourceHeight * scale));
            var view = new Rect(box.X, _direction < 0 ? box.Top : box.Bottom - lineHeight, box.Width, lineHeight);
            context.DrawRectangle(null, _accent, view);
        }
        if (!latest || _step <= 0 || _direction == 0) return;
        var y = _direction < 0 ? box.Top + _step * h : box.Bottom - _step * h;
        var marker = Math.Min(7, w * .27);
        context.DrawLine(_accent, new(box.Left, y), new(box.Left + marker, y));
        context.DrawLine(_accent, new(box.Right - marker, y), new(box.Right, y));
        if (_progress < 1 && kit.Motion.Mode == Services.MotionChoice.Full)
        {
            using var shade = context.PushOpacity(.24 * (1 - _progress));
            context.DrawRectangle(kit.Solid, null, new Rect(box.X, _direction < 0 ? box.Y : y, w, h * _step));
        }
    }

    public void Dispose()
    {
        _clock?.Cancel();
        _image?.Dispose(); _image = null;
        _previous?.Dispose(); _previous = null;
    }
}

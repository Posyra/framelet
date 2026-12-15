using Avalonia;

namespace Posyra.Framelet.Views;

/// <summary>Reserve the full native footprint, including the preview, at the selection's edge.</summary>
internal readonly record struct ScrollDock(PixelPoint Position, double Width, double Height, bool Expanded, bool Overlaps)
{
    public const int BarHeight = 56;
    public bool Stacked => !Expanded && Width < 376 && Height <= 100;

    public static ScrollDock Choose(PixelRect work, PixelRect? region, double scale, bool expanded, bool forced = false, bool review = false, bool atBottom = false)
    {
        var width = Math.Min(work.Width / scale - 8, review ? 472 : expanded ? 248 : 398);
        var height = Math.Min(work.Height / scale - 8, review ? 296 : expanded ? 248 : width < 376 ? 94 : BarHeight);
        var w = (int)Math.Ceiling(width * scale);
        var h = (int)Math.Ceiling(height * scale);
        var gap = (int)Math.Ceiling(12 * scale);
        var area = region ?? new PixelRect(work.Right, work.Y, 0, work.Height);
        var x = area.Center.X - w / 2;
        var y = area.Y + gap;
        if (area.Right + gap + w <= work.Right - 4) x = area.Right + gap;
        else if (area.X - gap - w >= work.X + 4) x = area.X - gap - w;
        else if (area.Bottom + gap + h <= work.Bottom - 4) y = area.Bottom + gap;
        else if (area.Y - gap - h >= work.Y + 4) y = area.Y - gap - h;
        else
        {
            if (expanded && !forced && !review) return Choose(work, region, scale, false, atBottom: atBottom);
            x = work.Right - w - gap;
            y = atBottom ? work.Bottom - h - gap : work.Y + gap;
        }
        x = Math.Clamp(x, work.X + 4, Math.Max(work.X + 4, work.Right - w - 4));
        y = Math.Clamp(y, work.Y + 4, Math.Max(work.Y + 4, work.Bottom - h - 4));
        return new(new PixelPoint(x, y), width, height, expanded && !review,
            region is { } target && new PixelRect(x - 4, y - 4, w + 8, h + 8).Intersects(target));
    }
}

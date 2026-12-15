using Avalonia;

namespace Posyra.Framelet.Views;

/// <summary>Reserve the full native footprint, including the preview, at the selection's edge.</summary>
internal readonly record struct ScrollDock(PixelPoint Position, double Width, double Height, bool Expanded, bool Overlaps)
{
    public const int BarHeight = 56;
    public bool Stacked => !Expanded && Width < 376 && Height <= 100;

    public ScrollDock At(PixelPoint requested, PixelRect work, PixelRect? region, double scale)
    {
        var w = (int)Math.Ceiling(Width * scale);
        var h = (int)Math.Ceiling(Height * scale);
        var gap = (int)Math.Ceiling(12 * scale);
        int Inset(int value, int start, int end)
        {
            if (end - start < gap * 2) return start + Math.Max(0, (end - start) / 2);
            if (value <= start + gap) return start + gap;
            if (value >= end - gap) return end - gap;
            return value;
        }
        var x = Inset(requested.X, work.X, work.Right - w);
        var y = Inset(requested.Y, work.Y, work.Bottom - h);
        return this with
        {
            Position = new(x, y),
            Overlaps = region is { } target && new PixelRect(x - 4, y - 4, w + 8, h + 8).Intersects(target)
        };
    }

    // A user-placed dock expands inward from its closest screen corner.
    public ScrollDock Beside(ScrollDock anchor, PixelRect work, PixelRect? region, double scale)
    {
        var x = anchor.Position.X;
        var y = anchor.Position.Y;
        if (x + anchor.Width * scale / 2 >= work.Center.X) x += (int)Math.Round((anchor.Width - Width) * scale);
        if (y + anchor.Height * scale / 2 >= work.Center.Y) y += (int)Math.Round((anchor.Height - Height) * scale);
        return At(new(x, y), work, region, scale);
    }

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

using Avalonia;
using Avalonia.Controls;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Ui;

/// <summary>Positions are in screen coordinates. Window dimensions are in logical Avalonia units.</summary>
internal readonly record struct FloatingPlacement(PixelRect Work, double Density, PixelPoint? Near, PixelRect? Selection)
{
    public static FloatingPlacement Choose(Screens screens, FloatingPosition mode, PixelPoint? pointer, PixelRect? selection = null)
    {
        var anchor = selection?.Center ?? (mode == FloatingPosition.Primary ? null : pointer);
        var screen = anchor is { } point ? screens.ScreenFromPoint(point) : null;
        screen ??= screens.Primary ?? screens.All.FirstOrDefault();
        var bounds = screen?.WorkingArea ?? new PixelRect(0, 0, 1366, 768);
        var density = OperatingSystem.IsMacOS() ? 1 : screen?.Scaling ?? 1;
        return new(bounds, density, mode == FloatingPosition.Pointer ? pointer : null, selection);
    }

    public double PinScale(int width, int height, int percent)
    {
        // A Retina capture includes twice as many source pixels per desktop point. Preserve
        // the screen footprint at 100% so a new pin overlays the source without a size jump.
        var original = Selection is { } area ? Math.Min((double)area.Width / width, (double)area.Height / height) / Density : 1d;
        var limit = Math.Min((Work.Width - 8d) / Density / width, (Work.Height - 8d) / Density / height);
        if (Selection is null) limit = Math.Min(Work.Width * .62 / Density / width, Work.Height * .66 / Density / height);
        return Math.Max(.001, Math.Min(original * percent / 100d, limit));
    }

    public PixelPoint Locate(double width, double height, int cascade = 0)
    {
        var w = (int)Math.Ceiling(width * Density);
        var h = (int)Math.Ceiling(height * Density);
        var step = (int)Math.Round(cascade % 7 * 18 * Density);
        var x = Work.Center.X - w / 2 + step;
        var y = Work.Center.Y - h / 2 + step;
        if (Selection is { } area)
        {
            x = area.Center.X - w / 2;
            y = area.Center.Y - h / 2;
        }
        else if (Near is { } point)
        {
            var gap = (int)Math.Round(15 * Density) + step;
            x = point.X + gap + w <= Work.Right ? point.X + gap : point.X - gap - w;
            y = point.Y + gap + h <= Work.Bottom ? point.Y + gap : point.Y - gap - h;
        }
        return new(Math.Clamp(x, Work.X, Math.Max(Work.X, Work.Right - w)),
            Math.Clamp(y, Work.Y, Math.Max(Work.Y, Work.Bottom - h)));
    }
}

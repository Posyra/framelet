using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Everywhere.I18N;
using Everywhere.Modding.Testing;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

/// <summary>Recreate the reported editor size using only the public fixture gallery as page content.</summary>
internal static class OverviewChecks
{
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var original = LocaleManager.CurrentLocale;
        try
        {
            foreach (var chinese in new[] { true, false })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var suffix = chinese ? ".zh-Hans" : "";
                var settings = new FrameletSettings
                {
                    Motion = MotionChoice.Full, Theme = chinese ? ThemeChoice.Light : ThemeChoice.Dark,
                    Palette = PaletteChoice.Iris, HasRoundedCorners = true, CaptureRadius = 32
                };
                var editor = new EditorWindow(Gallery(suffix), settings, () => new(Guid.Empty, "Example"), (_, _, _) => Task.FromResult(false))
                {
                    Width = 1080, Height = 720, WindowDecorations = WindowDecorations.None
                };
                editor.RestoreScroll(new(new(new(0, 0, 3840, 2160), []), FrameStyle.ForCapture(settings)), 0);
                editor.Show();
                try
                {
                    await SettleAsync(host, editor);
                    var surface = Find<Panel>(editor, "Editor");
                    var page = Find<PixelCanvas>(editor, "Canvas");
                    var header = Find<Border>(editor, "Header");
                    var tools = Find<Border>(editor, "Tools");
                    await AppearanceChecks.UntilAsync(host, () => page.Opacity == 1 && header.Opacity == 1 && tools.Opacity == 1);
                    await Task.Delay(230);
                    var fit = page.View;
                    page.Zoom(3.6, new(428, 212));
                    await AppearanceChecks.UntilAsync(host, () => !page.IsZooming);
                    var frames = 0;
                    var clean = true;
                    for (var n = 0; n < 3; n++)
                    {
                        page.Zoom(.04d / page.View.Scale, new(692, 627));
                        do
                        {
                            await Task.Delay(14);
                            await host.DrainUIAsync();
                            var current = page.View.ToView(page.Document.Image);
                            using var frame = new RenderTargetBitmap(PixelSize.FromSize(page.Bounds.Size, 1.5), new(144, 144));
                            frame.Render(page);
                            using var raster = Pixels.FromAvalonia(frame);
                            frames++;
                            for (var y = 0; y < raster.Height && clean; y += 5)
                            for (var x = 0; x < raster.Width && clean; x += 5)
                            {
                                var px = x / 1.5;
                                var py = y / 1.5;
                                if (px < current.Left - 2 || px > current.Right + 2 || py < current.Top - 2 || py > current.Bottom + 2)
                                    clean &= raster.GetPixel(x, y).Alpha == 0;
                                else if (px > current.Left + 6 && px < current.Right - 6 && py > current.Top + 6 && py < current.Bottom - 6)
                                    clean &= raster.GetPixel(x, y).Alpha == 255;
                            }
                        } while (page.IsZooming);
                        if (n != 2)
                        {
                            page.Zoom(n == 0 ? 4.9 : 1.7, new(569, 312));
                            await AppearanceChecks.UntilAsync(host, () => !page.IsZooming);
                        }
                    }
                    var box = page.View.ToView(page.Document.Image);
                    var first = header.TranslatePoint(new(0, header.Bounds.Height), surface);
                    var last = tools.TranslatePoint(default, surface);
                    check(clean && frames >= 3 && Math.Abs(page.View.Scale - .04f) < .00001 && first?.Y < box.Top && last?.Y > box.Bottom,
                        $"{frames} animated overview frames at fractional DPI keep the 3840 × 12374 page opaque, its desk clear and both bars outside the 4% page ({settings.Theme})");
                    Renders.Save(surface, output, "scroll-overview" + suffix, 2);
                    foreach (var scale in new[] { 1d, 1.25, 1.5, 2 })
                    {
                        using var raster = new RenderTargetBitmap(PixelSize.FromSize(surface.Bounds.Size, scale), new(96 * scale, 96 * scale));
                        raster.Render(surface);
                        using var pixels = Pixels.FromAvalonia(raster);
                        var clear = pixels.GetPixel(0, 0);
                        var tinted = 0;
                        for (var y = 0; y < pixels.Height; y += 4)
                        for (var x = 0; x < pixels.Width; x += 4)
                        {
                            var px = x / scale;
                            var py = y / scale;
                            if (px >= box.Left - 2 && px <= box.Right + 2 && py >= box.Top - 2 && py <= box.Bottom + 2) continue;
                            if (Math.Abs(px - 540) < header.Bounds.Width / 2 + 40 && py <= first!.Value.Y + 50) continue;
                            if (Math.Abs(px - 540) < tools.Bounds.Width / 2 + 40 && py >= last!.Value.Y - 40) continue;
                            if (pixels.GetPixel(x, y) != clear) tinted++;
                        }
                        check(tinted == 0, $"complete editor at {scale}x has no duplicate shadows outside the two toolbars ({tinted} stray desk points)");
                    }
                    KeyPress(editor, Key.W);
                    await AppearanceChecks.UntilAsync(host, () => !page.IsZooming);
                    page.Seek(.47);
                    await SettleAsync(host, editor);
                    Renders.Save(surface, output, "scroll-zoom" + suffix, 1.5);
                    KeyPress(editor, Key.D0);
                    await AppearanceChecks.UntilAsync(host, () => !page.IsZooming);
                    check(page.View == fit && !page.FitWidth && page.Scene.Crop == page.Document.Image,
                        "read and return to full-page view leave the original crop unmodified");
                }
                finally { editor.Close(); }
            }
        }
        finally { LocaleManager.CurrentLocale = original; }
    }

    private static SKBitmap Gallery(string suffix)
    {
        string[] names = [suffix.Length > 0 ? "intro" : "intro-dark", "home" + suffix, "editor" + suffix,
            "ask" + suffix, "pin" + suffix, "clipboard" + suffix];
        var page = CaptureSurface.Create(3840, 12374);
        var gallery = new List<SKBitmap>();
        try
        {
            foreach (var name in names) gallery.Add(Pixels.Decode(File.ReadAllBytes($"docs/images/{name}.png")));
            const int gap = 132;
            var w = Math.Min(page.Width - gap * 2, (page.Height - gap * (gallery.Count + 1)) / gallery.Sum(p => p.Height / (float)p.Width));
            using var canvas = new SKCanvas(page);
            canvas.Clear(SKColor.Parse(suffix.Length > 0 ? "#FFFFFF" : "#192233"));
            var y = (float)gap;
            foreach (var part in gallery)
            {
                var h = w * part.Height / part.Width;
                canvas.DrawBitmap(part, SKRect.Create((page.Width - w) / 2, y, w, h), Pixels.Smooth);
                y += h + gap;
            }
            page.SetImmutable();
            return page;
        }
        catch { page.Dispose(); throw; }
        finally { foreach (var item in gallery) item.Dispose(); }
    }
}

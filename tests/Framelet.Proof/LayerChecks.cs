using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

/// <summary>Only read the interior of an opaque synthetic test card. Never save or log screen pixels.</summary>
internal static class LayerChecks
{
    public static void Run(Action<bool, string> check)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();
        var backdrop = WindowAt(168, 128, Brushes.Cyan);
        var dock = WindowAt(124, 94, Brushes.Magenta);
        try
        {
            var display = backdrop.Screens.Primary ?? throw new InvalidOperationException();
            backdrop.Content = new StackPanel
            {
                Children = { new Border { Background = Brushes.Yellow, Height = 64 }, new Border { Background = Brushes.Cyan, Height = 64 } }
            };
            var origin = display.WorkingArea.Position + new PixelPoint(30, 30);
            backdrop.Position = origin;
            dock.Position = origin + new PixelPoint(21, 17);
            Show(backdrop);
            Show(dock);
            var desktop = display.Bounds;
            var scale = display.Scaling;
            var source = new Box(0, 0, (int)(desktop.Width * scale), (int)(desktop.Height * scale));
            var bounds = new PixelRect(backdrop.Position + new PixelPoint(30, 24), new PixelSize(100, 80));
            if (!new PixelRect(backdrop.Position, new PixelSize(168, 128)).Contains(bounds) ||
                !new PixelRect(dock.Position, new PixelSize(124, 94)).Contains(bounds)) throw new InvalidOperationException("Card moved.");
            var crop = Region.ToSource(desktop, source, bounds);
            var area = new Region(desktop, source, new(crop.X + 1, crop.Y + 1, crop.Width - 3, crop.Height - 2));
            var number = ScrollCapture.WindowNumber(dock);
            var ok = number != 0;
            for (var n = 0; n < 4; n++)
            {
                using var frame = ScrollCapture.Below(area, number, default);
                ok &= dock.IsVisible && dock.Opacity == 1 && frame is not null && frame.Width == area.Selection.Width && frame.Height == area.Selection.Height;
                if (frame is null) break;
                var split = (int)(40 * scale) - 1;
                for (var y = 0; y < frame.Height; y++)
                {
                    var color = frame.GetPixel(frame.Width / 2, y);
                    ok &= color.Green > 190 && color.Alpha == 255 && (y < split ? color.Red > color.Blue + 50 : color.Blue > color.Red + 50);
                }
            }
            check(ok, "Quartz repeatedly captures the underlying two-tone card to the exact Retina row while the foreground panel remains visible");
        }
        finally { dock.Close(); backdrop.Close(); }

        static Window WindowAt(int width, int height, IBrush fill) => new()
        {
            Width = width, Height = height, ShowActivated = false, Topmost = true, Background = fill, CanResize = false,
            ShowInTaskbar = false, IsHitTestVisible = false, WindowDecorations = WindowDecorations.None, WindowStartupLocation = WindowStartupLocation.Manual
        };
        static void Show(Window window)
        {
            if (window.TryGetPlatformHandle() is IMacOSTopLevelPlatformHandle mac) Apple.Send(mac.NSWindow, "setIgnoresMouseEvents:", 1);
            window.Show();
            using var done = new CancellationTokenSource(210);
            Dispatcher.UIThread.MainLoop(done.Token);
        }
    }
}

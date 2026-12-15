using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Everywhere.Interop;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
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
            check(ok, "Quartz repeatedly captures the two-tone card at the expected backing row with the foreground panel visible");
            if (ok) LiveDock(backdrop, area, dock, scale, check);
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

    // Drive a real ScrollWindow over a synthetic image, with no system-level
    // input, no host screenshot fallback and no capture of the surrounding desktop.
    private static void LiveDock(Window card, Region area, Window marker, double scale, Action<bool, string> check)
    {
        var origin = card.Position;
        var view = new Image { Stretch = Stretch.Fill };
        var pictures = new List<Avalonia.Media.Imaging.Bitmap>();
        var steps = new[] { 0, 9, 25, 43, 58 };
        var expected = new List<byte>();
        var reads = 0;
        var fades = 0;
        var reopens = 0;
        ScrollWindow? live = null;
        try
        {
            card.Content = view;
            // Obtain the reference independently, before constructing the panel.
            // The older marker must leave the stack before the actual capture.
            var markerId = ScrollCapture.WindowNumber(marker);
            for (var i = 0; i < steps.Length; i++)
            {
                using var pixels = PixelChecks.Pattern((int)Math.Round(card.Width * scale), (int)Math.Round(card.Height * scale), (int)Math.Round(steps[i] * scale));
                pictures.Add(Pixels.ToAvalonia(pixels));
                ChangePattern(i);
                using var reference = Sample(markerId);
                var count = i == 0 ? reference.Height : (int)Math.Round((steps[i] - steps[i - 1]) * scale);
                expected.AddRange(reference.GetPixelSpan(0, reference.Height - count).ToArray());
            }
            ChangePattern(0);
            var first = Sample(markerId);
            marker.Hide();
            var helper = DispatchProxy.Create<IWindowHelper, PassivePanel>();
            live = new ScrollWindow(first, area, new FrameletSettings { ScrollInterval = 160, Motion = MotionChoice.Full }, helper,
                _ => { reads++; throw new InvalidOperationException("Toolbar missed the test card."); }, 1, default);
            live.Position = origin;
            live.Opened += (_, _) => reopens++;
            live.Show();
            Pump(550);
            var bar = PickerChecks.Find<Border>(live, "ScrollStatus");
            var status = PickerChecks.Find<TextBlock>(live, "ScrollSummary");
            var preview = PickerChecks.Find<ScrollPreview>(live, "ScrollPreview");
            var finish = PickerChecks.Find<Button>(live, "FinishScroll");
            void Observe(object? sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == Visual.OpacityProperty || e.Property == Visual.IsVisibleProperty)
                {
                    fades++;
                    Console.WriteLine($"Changed {sender?.GetType().Name} {e.Property.Name} from {e.OldValue} to {e.NewValue}");
                }
            }
            foreach (var part in new Control[] { live, bar, status, finish }) part.PropertyChanged += Observe;
            var peer = ScrollCapture.WindowNumber(live);
            var covered = new PixelRect(live.Position, PixelSize.FromSize(live.ClientSize, 1)).Intersects(area.ScreenSelection);
            for (var i = 1; i < steps.Length; i++)
            {
                ChangePattern(i);
                for (var n = 0; n < 32 && preview.Pages <= i; n++) Pump(35);
                if (preview.Pages != i + 1)
                {
                    Console.WriteLine($"Missing frame {i} at {status.Text}, {PickerChecks.Find<TextBlock>(live, "ScrollGuide").Text}, at={live.Position}, {live.ClientSize}, overlaps={covered}, active={live.IsVisible}");
                    break;
                }
                covered &= live.IsVisible && live.Position == origin && bar.Opacity == 1 && ScrollCapture.WindowNumber(live) == peer;
            }
            Pump(330);
            foreach (var part in new Control[] { live, bar, status, finish }) part.PropertyChanged -= Observe;
            check(covered && reopens == 1 && fades == 0 && reads == 0 && preview.Pages == steps.Length,
                $"real overlapping macOS panel accepts {preview.Pages - 1} scroll steps ({scale}x, {reopens} opens, {fades} visibility or opacity changes, {reads} fallback calls)");
            live.Stop(true);
            for (var n = 0; n < 100 && !live.Completion.IsCompleted; n++) Pump(25);
            if (!live.Completion.IsCompleted) throw new TimeoutException("Native panel failed to finish.");
            using var page = live.Completion.GetAwaiter().GetResult();
            check(page is not null && page.Height == area.Selection.Height + (int)Math.Round(steps[^1] * scale) &&
                page.GetPixelSpan().SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(expected)),
                "the native scrolling result matches every row of the moving test card with no dock pixels");
        }
        finally
        {
            if (live is { IsVisible: true }) { live.Stop(false); Pump(280); if (live.IsVisible) live.Close(); }
            view.Source = null;
            foreach (var frame in pictures) frame.Dispose();
        }

        void ChangePattern(int index)
        {
            view.Source = pictures[index];
            Pump(120);
        }
        SKBitmap Sample(uint window)
        {
            if (!card.IsVisible || card.Position != origin || !new PixelRect(origin, PixelSize.FromSize(card.ClientSize, 1)).Contains(area.ScreenSelection))
                throw new InvalidOperationException("Test card no longer covers the sampling area.");
            return ScrollCapture.Below(area, window, default) ?? throw new InvalidOperationException("No test card returned.");
        }
        static void Pump(int ms)
        {
            using var timer = new CancellationTokenSource(ms);
            Dispatcher.UIThread.MainLoop(timer.Token);
        }
    }

    public class PassivePanel : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IWindowHelper.SetWindowProperties) || args?[0] is not Window window ||
                window.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle mac) throw new InvalidOperationException();
            Apple.Send(mac.NSWindow, "setIgnoresMouseEvents:", 1);
            Apple.Send(mac.NSWindow, "setLevel:", 1000);
            return null;
        }
    }
}

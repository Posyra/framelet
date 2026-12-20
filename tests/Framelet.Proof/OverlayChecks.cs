using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

/// <summary>Probe real desktop windows using synthetic pixels, without activation, mouse input, clipboard access or screen recording.</summary>
internal static class OverlayChecks
{
    public static void Run(Action<bool, string> check)
    {
        if (OperatingSystem.IsLinux() && (Environment.GetEnvironmentVariable("FRAMELET_TEST_XVFB") != "isolated" || DesktopPortal.IsWayland))
            throw new InvalidOperationException("Only run the Linux overlay check in the isolated virtual desktop.");
        AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();
        var shell = new Window { ShowActivated = false, ShowInTaskbar = false };
        try
        {
            check(shell.Screens.ScreenCount > 0, "the desktop reports at least one display");
            if (OperatingSystem.IsMacOS()) CheckHistoryPanel(check);
            foreach (var screen in shell.Screens.All) Probe(screen, check);
        }
        finally { shell.Close(); }
    }

    private static void CheckHistoryPanel(Action<bool, string> check)
    {
        static nint Foreground() => Apple.Send(Apple.Send(Apple.Send(Apple.objc_getClass("NSWorkspace"), "sharedWorkspace"),
            "frontmostApplication"), "processIdentifier");
        Pump();
        var before = Foreground();
        var panel = new Window(PickerInput.CreateWindow(true))
        {
            ShowActivated = false, IsHitTestVisible = false, ShowInTaskbar = false, Opacity = 0,
            WindowDecorations = WindowDecorations.None, Width = 376, Height = 373
        };
        try
        {
            var handle = (panel.TryGetPlatformHandle() as IMacOSTopLevelPlatformHandle)?.NSWindow ?? 0;
            check(handle != 0 && (byte)Apple.Send(handle, "isKindOfClass:", Apple.objc_getClass("NSPanel")) != 0 &&
                (Apple.Send(handle, "styleMask") & 128) != 0, "the actual macOS history peer is non-activating from construction");
            panel.Show();
            Pump();
            var same = Foreground() == before;
            var entered = Foreground() == Environment.ProcessId;
            var wasFront = before == Environment.ProcessId;
            check(!panel.IsActive && same, $"mapping the passive history panel keeps the previous foreground app (key {panel.IsActive}, same {same}, test app {wasFront} → {entered})");
        }
        finally { panel.Close(); }
    }

    private static void Probe(Screen screen, Action<bool, string> check)
    {
        var target = screen.Bounds;
        Console.WriteLine($"Display {target} working area {screen.WorkingArea} scale {screen.Scaling}");
        var mac = OperatingSystem.IsMacOS();
        var density = mac ? 1 : screen.Scaling;
        var size = new Size(target.Width / density, target.Height / density);
        var factor = (long)target.Width * target.Height <= 10_000_000 ? 2 : 1;
        var source = new SKBitmap(target.Width * factor, target.Height * factor);
        source.Erase(SKColors.SkyBlue);
        var window = new EditorWindow(source, new FrameletSettings(), () => new(Guid.Empty, "Test"), (_, _, _) => Task.FromResult(false), target, scaling: density)
        {
            ShowActivated = false, IsHitTestVisible = false, Opacity = 0, Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent]
        };
        try
        {
            nint handle = 0;
            if (mac)
            {
                handle = (window.TryGetPlatformHandle() as IMacOSTopLevelPlatformHandle)?.NSWindow ?? 0;
                if (handle == 0) throw new InvalidOperationException("Missing AppKit window.");
                SetAlpha(handle, sel_registerName("setAlphaValue:"), 0);
                Apple.Send(handle, "setIgnoresMouseEvents:", 1);
                Apple.Send(handle, "setLevel:", 1000);
            }
            window.Show();
            Pump();
            var canvas = PickerChecks.Find<PixelCanvas>(window, "Canvas");
            bool Covers(Size actual) => Math.Abs(actual.Width * density - target.Width) <= .5 && Math.Abs(actual.Height * density - target.Height) <= .5;
            check(window.Position == target.Position && Covers(window.ClientSize),
                $"native client covers the full display including system bars ({window.Position}, {window.ClientSize})");
            var box = canvas.View.ToView(canvas.Document.Image);
            check(Covers(canvas.Bounds.Size) && box.Left == 0 && box.Top == 0 && Covers(new Size(box.Width, box.Height)),
                $"the canvas reaches all four screen edges ({canvas.Bounds}, image {box})");
            var corner = canvas.View.ToSource((float)canvas.Bounds.Width, (float)canvas.Bounds.Height);
            check(canvas.DisplayZoom == 1 && Math.Abs(corner.X - source.Width) < .01 && Math.Abs(corner.Y - source.Height) < .01,
                "a HiDPI image opens at 100% and hit testing reaches the last backing pixel");
            check(window.Topmost && (!mac || Apple.Send(handle, "level") >= 1000), "selection overlay retains its native level");
            window.PlatformImpl?.Resize(new Size(size.Width - 80, size.Height - 107), WindowResizeReason.Application);
            Pump();
            check(Covers(window.ClientSize) && window.Position == target.Position && Covers(canvas.Bounds.Size),
                "a late work-area resize cannot expose a second taskbar or push the display off screen");
            var selects = 0;
            window.TextInputModeChanged += typing =>
            {
                if (typing) return;
                selects++;
                // Match the host's restored WindowLayer.Overlay on return from input.
                if (mac) Apple.Send(handle, "setLevel:", 1000);
            };
            canvas.Select(new(12, 24, 420, 250));
            window.Shortcut(EditorWindow.CommandKey.Ask);
            for (var i = 0; i < 15 && !window.Pending.IsCompleted; i++) Pump();
            Pump();
            check(window.Pending.IsCompletedSuccessfully && !window.Topmost && (!mac || Apple.Send(handle, "level") == 0) &&
                Covers(window.ClientSize) && PickerChecks.Find<TextBox>(window, "Question").IsEffectivelyVisible,
                "F2 presents the question at normal window level below candidate panels without shrinking the screen");
            PickerChecks.KeyPress(window, Key.Escape);
            Pump();
            check(selects == 1 && window.Topmost && (!mac || Apple.Send(handle, "level") >= 1000) && Covers(window.ClientSize) && window.Selection.Width == 420,
                "Escape requests the host overlay layer again with the full frame and crop intact");
        }
        finally { window.Close(); }
    }

    private static void Pump()
    {
        using var finish = new CancellationTokenSource(TimeSpan.FromMilliseconds(180));
        Dispatcher.UIThread.MainLoop(finish.Token);
    }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] private static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SetAlpha(nint receiver, nint selector, double alpha);
}

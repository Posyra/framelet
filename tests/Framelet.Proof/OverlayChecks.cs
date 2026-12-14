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

/// <summary>Probe real NSWindows using synthetic pixels, without activation, mouse input, clipboard access or screen recording.</summary>
internal static class OverlayChecks
{
    public static void Run(Action<bool, string> check)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();
        var shell = new Window { ShowActivated = false, ShowInTaskbar = false };
        try
        {
            check(shell.Screens.ScreenCount > 0, "AppKit reports a real display");
            foreach (var screen in shell.Screens.All) Probe(screen, check);
        }
        finally { shell.Close(); }
    }

    private static void Probe(Screen screen, Action<bool, string> check)
    {
        var target = screen.Bounds;
        Console.WriteLine($"Display {target} working area {screen.WorkingArea} scale {screen.Scaling}");
        var source = new SKBitmap(target.Width * 2, target.Height * 2);
        source.Erase(SKColors.SkyBlue);
        var window = new EditorWindow(source, new FrameletSettings(), () => new(Guid.Empty, "Test"), (_, _, _) => Task.FromResult(false), target)
        {
            ShowActivated = false, IsHitTestVisible = false, Opacity = 0, Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent]
        };
        try
        {
            if (window.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle { NSWindow: var handle } || handle == 0)
                throw new InvalidOperationException("Missing AppKit window.");
            SetAlpha(handle, sel_registerName("setAlphaValue:"), 0);
            Apple.Send(handle, "setIgnoresMouseEvents:", 1);
            Apple.Send(handle, "setLevel:", 1000);
            window.Show();
            Pump();
            var canvas = PickerChecks.Find<PixelCanvas>(window, "Canvas");
            var size = new Size(target.Width, target.Height);
            check(window.Position == target.Position && window.ClientSize == size,
                $"native window covers the full display including the menu bar and Dock ({window.Position}, {window.ClientSize})");
            check(canvas.Bounds.Size == size && canvas.View.ToView(canvas.Document.Image) == SKRect.Create(target.Width, target.Height),
                $"the canvas reaches all four screen edges ({canvas.Bounds}, image {canvas.View.ToView(canvas.Document.Image)})");
            check(canvas.DisplayZoom == 1 && canvas.View.Scale == .5f && canvas.View.ToSource(target.Width, target.Height) == new SKPoint(target.Width * 2, target.Height * 2),
                "a Retina image opens at 100% and hit testing reaches the last backing pixel");
            check(Apple.Send(handle, "level") >= 1000, "selection overlay retains its native level");
            window.PlatformImpl?.Resize(new Size(target.Width - 80, target.Height - 107), WindowResizeReason.Application);
            Pump();
            check(window.ClientSize == size && window.Position == target.Position && canvas.Bounds.Size == size,
                "a late work-area resize cannot expose a second Dock or push the display off screen");
            var selects = 0;
            window.TextInputModeChanged += typing =>
            {
                if (typing) return;
                selects++;
                // Match the host's restored WindowLayer.Overlay on return from input.
                Apple.Send(handle, "setLevel:", 1000);
            };
            canvas.Select(new(12, 24, 420, 250));
            window.Shortcut(EditorWindow.CommandKey.Ask);
            for (var i = 0; i < 15 && !window.Pending.IsCompleted; i++) Pump();
            Pump();
            check(window.Pending.IsCompletedSuccessfully && !window.Topmost && Apple.Send(handle, "level") == 0 &&
                window.ClientSize == size && PickerChecks.Find<TextBox>(window, "Question").IsEffectivelyVisible,
                "F2 presents the question on a normal NSWindow below candidate panels without shrinking the screen");
            PickerChecks.KeyPress(window, Key.Escape);
            Pump();
            check(selects == 1 && Apple.Send(handle, "level") >= 1000 && window.ClientSize == size && window.Selection.Width == 420,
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

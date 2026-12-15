using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Platform;

/// <summary>Keep the non-activating controls visible while reading the pixels below them.</summary>
internal static class ScrollCapture
{
    // Affinity belongs only to this top-level window and dies with its HWND. Older
    // systems might return a black rectangle instead of excluding the window.
    public static bool Exclude(Window window) => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) &&
        window.TryGetPlatformHandle() is { HandleDescriptor: "HWND", Handle: not 0 } peer &&
        SetWindowDisplayAffinity(peer.Handle, 0x11);

    public static uint WindowNumber(Window window)
    {
        if (!OperatingSystem.IsMacOS() || window.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle { NSWindow: not 0 } mac) return 0;
        var number = Apple.Send(mac.NSWindow, "windowNumber");
        return (long)number is > 0 and <= uint.MaxValue ? (uint)number : 0;
    }

    // Everywhere's macOS display provider uses the Quartz window list in top-left
    // desktop points. Use that same compositor and color space, restricted to the
    // selected region behind our own panel. Do not prompt for additional permission.
    public static SKBitmap? Below(Region region, uint number, CancellationToken token)
    {
        if (number == 0 || !OperatingSystem.IsMacOS()) return null;
        token.ThrowIfCancellationRequested();
        try
        {
            if (!CGPreflightScreenCaptureAccess()) return null;
            var screen = region.Desktop;
            if (CGGetDisplaysWithPoint(new(screen.Center.X, screen.Center.Y), 1, out var display, out var count) != 0 ||
                count != 1 || CGDisplayBounds(display) != new Rectangle(screen.X, screen.Y, screen.Width, screen.Height)) return null;
            var frame = region.ScreenSelection;
            const uint onScreenBelowWindow = 1 << 2;
            var image = CGWindowListCreateImage(new(frame.X, frame.Y, frame.Width, frame.Height), onScreenBelowWindow, number, 0);
            if (image == 0) return null;
            try { return Rasterize(image, region, frame, token); }
            finally { CGImageRelease(image); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    private static SKBitmap? Rasterize(nint image, Region region, PixelRect frame, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var crop = region.Selection;
        var result = CaptureSurface.Create(crop.Width, crop.Height);
        try
        {
            var colors = CGColorSpaceCreateDeviceRGB();
            if (colors == 0) { result.Dispose(); return null; }
            const uint premultipliedBgra = (2u << 12) | 2u;
            nint context;
            try
            {
                context = CGBitmapContextCreate(result.GetPixels(), crop.Width, crop.Height, 8, result.RowBytes, colors, premultipliedBgra);
            }
            finally { CGColorSpaceRelease(colors); }
            if (context == 0) { result.Dispose(); return null; }
            try
            {
                // ScreenSelection rounds outward in points. Undo the sub-point
                // expansion in backing pixels, including the inverted Quartz Y axis.
                var sx = (double)region.Source.Width / region.Desktop.Width;
                var sy = (double)region.Source.Height / region.Desktop.Height;
                var x = (frame.X - region.Desktop.X) * sx - crop.X;
                var y = crop.Bottom - (frame.Bottom - region.Desktop.Y) * sy;
                CGContextClearRect(context, new(0, 0, crop.Width, crop.Height));
                CGContextDrawImage(context, new(x, y, frame.Width * sx, frame.Height * sy), image);
            }
            finally { CGContextRelease(context); }
            token.ThrowIfCancellationRequested();
            // Quartz may return a fully transparent surface when the display goes away.
            if (result.GetPixel(crop.Width / 2, crop.Height / 2).Alpha == 0) { result.Dispose(); return null; }
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct PointD(double X, double Y);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Rectangle(double X, double Y, double Width, double Height);
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [DllImport("user32")] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport(Graphics)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool CGPreflightScreenCaptureAccess();
    [DllImport(Graphics)] private static extern int CGGetDisplaysWithPoint(PointD point, uint maximum, out uint display, out uint count);
    [DllImport(Graphics)] private static extern Rectangle CGDisplayBounds(uint display);
    [DllImport(Graphics)] private static extern nint CGWindowListCreateImage(Rectangle region, uint options, uint window, uint imageOptions);
    [DllImport(Graphics)] private static extern void CGImageRelease(nint image);
    [DllImport(Graphics)] private static extern nint CGColorSpaceCreateDeviceRGB();
    [DllImport(Graphics)] private static extern void CGColorSpaceRelease(nint colors);
    [DllImport(Graphics)] private static extern nint CGBitmapContextCreate(nint data, nint width, nint height, nint bits, nint stride, nint colors, uint info);
    [DllImport(Graphics)] private static extern void CGContextClearRect(nint context, Rectangle rect);
    [DllImport(Graphics)] private static extern void CGContextDrawImage(nint context, Rectangle rect, nint image);
    [DllImport(Graphics)] private static extern void CGContextRelease(nint context);
}

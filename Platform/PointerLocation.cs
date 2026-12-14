using System.Runtime.InteropServices;
using Avalonia;

namespace Posyra.Framelet.Platform;

/// <summary>Read a desktop point on demand without installing an input hook.</summary>
internal static class PointerLocation
{
    public static PixelPoint? Read()
    {
        try
        {
            if (OperatingSystem.IsWindows() && GetCursorPos(out var position)) return new(position.X, position.Y);
            if (OperatingSystem.IsMacOS())
            {
                var ev = CGEventCreate(0);
                if (ev == 0) return null;
                try
                {
                    var point = CGEventGetLocation(ev);
                    return new((int)Math.Floor(point.X), (int)Math.Floor(point.Y));
                }
                finally { CFRelease(ev); }
            }
            if (OperatingSystem.IsLinux() && !DesktopPortal.IsWayland)
            {
                var display = XOpenDisplay(0);
                if (display == 0) return null;
                try
                {
                    return XQueryPointer(display, XDefaultRootWindow(display), out _, out _, out var x, out var y, out _, out _, out _) == 0
                        ? null : new PixelPoint(x, y);
                }
                finally { XCloseDisplay(display); }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or PlatformNotSupportedException) { }
        return null;
    }

    // Combined session, left / right / other button down. No keyboard events or event data.
    public static uint MacPressCount() => unchecked(CGEventSourceCounterForEventType(0, 1) +
        CGEventSourceCounterForEventType(0, 3) + CGEventSourceCounterForEventType(0, 25));

    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string X11 = "libX11.so.6";
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Position(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct DesktopPoint(double X, double Y);
    [DllImport("user32")] private static extern bool GetCursorPos(out Position position);
    [DllImport(Graphics)] private static extern uint CGEventSourceCounterForEventType(int state, uint eventType);
    [DllImport(Graphics)] private static extern nint CGEventCreate(nint source);
    [DllImport(Graphics)] private static extern DesktopPoint CGEventGetLocation(nint ev);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")] private static extern void CFRelease(nint obj);
    [DllImport(X11)] private static extern nint XOpenDisplay(nint name);
    [DllImport(X11)] private static extern int XCloseDisplay(nint display);
    [DllImport(X11)] private static extern nuint XDefaultRootWindow(nint display);
    [DllImport(X11)] private static extern int XQueryPointer(nint display, nuint window, out nuint root, out nuint child, out int x, out int y, out int wx, out int wy, out uint mask);
}

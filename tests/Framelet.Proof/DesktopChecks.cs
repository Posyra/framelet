using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Posyra.Framelet.Platform;

namespace Posyra.Framelet.Proof;

/// <summary>Register keys on dedicated CI desktops. No physical keystrokes are generated.</summary>
internal static class DesktopChecks
{
    public static void Run(Action<bool, string> check)
    {
        if (OperatingSystem.IsMacOS()) { MacShortcutChecks.Run(check); return; }
        if (OperatingSystem.IsLinux())
        {
            if (Environment.GetEnvironmentVariable("FRAMELET_TEST_XVFB") != "isolated" || DesktopPortal.IsWayland)
                throw new InvalidOperationException("Only run this test in a disposable Xvfb session.");
            // A real desktop always has a connected window manager. Keep an independent
            // client alive so Xvfb cannot reset when the final key owner disconnects.
            var desktop = XOpenDisplay(0);
            if (desktop == 0) throw new InvalidOperationException("Cannot initialize the isolated Xvfb desktop.");
            try
            {
                for (var attempt = 0; attempt < 3; attempt++) TestKeys(() => new X11Keys(), check);
                TestSelection(check);
            }
            finally { XCloseDisplay(desktop); }
            return;
        }
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();
        var window = new Window { ShowInTaskbar = false, ShowActivated = false };
        try { TestKeys(() => new WindowsKeys(window), check); }
        finally { window.Close(); }
    }

    private static void TestKeys(Func<IFunctionKeys> create, Action<bool, string> check)
    {
        Key[] keys = [Key.F1, Key.F2, Key.F3];
        using (var active = create())
        using (var other = create())
        {
            foreach (var key in keys)
            {
                check(active.TryRegister(key, () => { }), $"the desktop grants {key}");
                check(!other.TryRegister(key, () => { }), $"another owner cannot steal {key}");
            }
        }
        using var next = create();
        foreach (var key in keys) check(next.TryRegister(key, () => { }), $"the released {key} is available again");
    }

    private static void TestSelection(Action<bool, string> check)
    {
        using var clock = X11Clipboard.Open() ?? throw new InvalidOperationException("An XFixes Xvfb display is required.");
        var display = XOpenDisplay(0);
        if (display == 0) throw new InvalidOperationException("No virtual display.");
        try
        {
            var owner = XCreateSimpleWindow(display, XDefaultRootWindow(display), 0, 0, 1, 1, 0, 0, 0);
            var clipboard = XInternAtom(display, "CLIPBOARD", 0);
            var primary = XInternAtom(display, "PRIMARY", 0);
            var start = clock.Read();
            long? Set(nuint atom)
            {
                XSetSelectionOwner(display, atom, owner, 0);
                XSync(display, 0);
                clock.Synchronize();
                return clock.Read();
            }
            check(start is not null && Set(primary) == start, "selecting text without copying is ignored");
            var next = Set(clipboard);
            check(next > start && clock.Read() == next, "a change increments the clock once and idling does not");
            var repeated = Set(clipboard);
            check(repeated > next, "the same application can copy multiple times");
            XDestroyWindow(display, owner);
            XSync(display, 0);
            clock.Synchronize();
            check(clock.Read() > repeated, "a vanished clipboard owner is detected");
        }
        finally { XCloseDisplay(display); }
    }

    private const string X11 = "libX11.so.6";
    [DllImport(X11)] private static extern nint XOpenDisplay(nint name);
    [DllImport(X11)] private static extern int XCloseDisplay(nint display);
    [DllImport(X11)] private static extern nuint XDefaultRootWindow(nint display);
    [DllImport(X11)] private static extern nuint XCreateSimpleWindow(nint display, nuint parent, int x, int y, uint width, uint height, uint borderWidth, nuint border, nuint background);
    [DllImport(X11)] private static extern int XDestroyWindow(nint display, nuint window);
    [DllImport(X11)] private static extern nuint XInternAtom(nint display, string name, int onlyIfExists);
    [DllImport(X11)] private static extern int XSetSelectionOwner(nint display, nuint selection, nuint owner, nuint time);
    [DllImport(X11)] private static extern int XSync(nint display, int discard);
}

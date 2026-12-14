using System.Runtime.InteropServices;

namespace Posyra.Framelet.Platform;

/// <summary>
/// Holds only the identity of the focus that preceded the chooser. Never reads field contents.
/// Actions are limited to one ordinary paste gesture after an explicit selection and a focus recheck.
/// </summary>
internal abstract class PasteTarget : IDisposable
{
    public static PasteTarget? Capture()
    {
        try
        {
            if (OperatingSystem.IsMacOS()) return MacTarget.CaptureFocus();
            if (OperatingSystem.IsWindows()) return WindowsTarget.CaptureFocus();
            if (OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) &&
                !string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase))
                return X11Target.CaptureFocus();
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        return null;
    }

    public async Task<bool> PasteAsync(Func<bool> isClipboardCurrent, Func<CancellationToken, Task<bool>> verifyContent, CancellationToken token)
    {
        try
        {
            // Give the picker a chance to close. Never change focus while a different application is active.
            await Task.Delay(45, token);
            if (!isClipboardCurrent() || !TryRestore()) return false;
            for (var i = 0; i < 14; i++)
            {
                await Task.Delay(30, token);
                if (!isClipboardCurrent()) return false;
                if (!IsReady()) continue;
                if (!await verifyContent(token)) return false;
                token.ThrowIfCancellationRequested();
                return isClipboardCurrent() && IsReady() && SendPaste();
            }
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException)) { }
        return false;
    }

    protected abstract bool TryRestore();
    protected abstract bool IsReady();
    protected abstract bool SendPaste();
    public virtual void Dispose() { }

    private sealed class MacTarget(int pid, nint focused) : PasteTarget
    {
        private const string Apps = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
        private const string Core = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        private nint _focused = focused;
        private static int Foreground => (int)Apple.Send(Apple.Send(Apple.Send(Apple.objc_getClass("NSWorkspace"), "sharedWorkspace"),
            "frontmostApplication"), "processIdentifier");

        public static MacTarget? CaptureFocus()
        {
            if (!AXIsProcessTrusted() || !CGPreflightPostEventAccess()) return null;
            var pid = Foreground;
            if (pid <= 0) return null;
            var focus = Focus(pid);
            return focus != 0 ? new(pid, focus) : null;
        }

        private static nint Focus(int process)
        {
            var app = AXUIElementCreateApplication(process);
            if (app == 0) return 0;
            var name = CFStringCreateWithCString(0, "AXFocusedUIElement", 0x08000100);
            try
            {
                AXUIElementSetMessagingTimeout(app, .12f);
                return AXUIElementCopyAttributeValue(app, name, out var element) == 0 ? element : 0;
            }
            finally
            {
                if (name != 0) CFRelease(name);
                CFRelease(app);
            }
        }

        protected override bool TryRestore()
        {
            var active = Foreground;
            if (active == pid) return true;
            if (active != Environment.ProcessId) return false;
            var app = Apple.Send(Apple.objc_getClass("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
            return app != 0 && (byte)Apple.Send(app, "activateWithOptions:", 2) != 0;
        }

        protected override bool IsReady()
        {
            if (Foreground != pid || (CGEventSourceFlagsState(0) & 0x1e0000) != 0) return false;
            var now = Focus(pid);
            if (now == 0) return false;
            try { return _focused != 0 && CFEqual(_focused, now); }
            finally { CFRelease(now); }
        }

        protected override bool SendPaste()
        {
            var press = CGEventCreateKeyboardEvent(0, 9, true);
            var release = CGEventCreateKeyboardEvent(0, 9, false);
            try
            {
                if (press == 0 || release == 0 || Foreground != pid) return false;
                CGEventSetFlags(press, 1UL << 20);
                CGEventSetFlags(release, 1UL << 20);
                CGEventPostToPid(pid, press);
                CGEventPostToPid(pid, release);
                return true;
            }
            finally
            {
                if (press != 0) CFRelease(press);
                if (release != 0) CFRelease(release);
            }
        }

        public override void Dispose()
        {
            if (_focused != 0) CFRelease(_focused);
            _focused = 0;
        }

        [DllImport(Apps)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool AXIsProcessTrusted();
        [DllImport(Apps)] private static extern nint AXUIElementCreateApplication(int pid);
        [DllImport(Apps)] private static extern int AXUIElementSetMessagingTimeout(nint app, float seconds);
        [DllImport(Apps)] private static extern int AXUIElementCopyAttributeValue(nint app, nint key, out nint result);
        [DllImport(Core)] private static extern nint CFStringCreateWithCString(nint allocator, string value, uint encoding);
        [DllImport(Core)] private static extern void CFRelease(nint cf);
        [DllImport(Core)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool CFEqual(nint a, nint b);
        [DllImport(Graphics)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool CGPreflightPostEventAccess();
        [DllImport(Graphics)] private static extern ulong CGEventSourceFlagsState(int state);
        [DllImport(Graphics)] private static extern nint CGEventCreateKeyboardEvent(nint source, ushort key, [MarshalAs(UnmanagedType.I1)] bool down);
        [DllImport(Graphics)] private static extern void CGEventSetFlags(nint ev, ulong flags);
        [DllImport(Graphics)] private static extern void CGEventPostToPid(int pid, nint ev);
    }

    private sealed class WindowsTarget(nint window, nint control, uint process) : PasteTarget
    {
        public static WindowsTarget? CaptureFocus()
        {
            var window = GetForegroundWindow();
            if (window == 0) return null;
            var thread = GetWindowThreadProcessId(window, out var pid);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
            return thread != 0 && GetGUIThreadInfo(thread, ref info) && info.Focus != 0 ? new(window, info.Focus, pid) : null;
        }

        protected override bool TryRestore()
        {
            var current = GetForegroundWindow();
            if (current == window) return true;
            GetWindowThreadProcessId(current, out var owner);
            GetWindowThreadProcessId(window, out var target);
            return owner == Environment.ProcessId && target == process && SetForegroundWindow(window);
        }

        protected override bool IsReady()
        {
            if (GetForegroundWindow() != window || IsDown(0x10) || IsDown(0x11) || IsDown(0x12) || IsDown(0x5b) || IsDown(0x5c)) return false;
            var thread = GetWindowThreadProcessId(window, out var pid);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
            return pid == process && GetGUIThreadInfo(thread, ref info) && info.Focus == control;
        }

        private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

        protected override bool SendPaste()
        {
            var events = new[] { Input.Key(0x11), Input.Key(0x56), Input.Key(0x56, true), Input.Key(0x11, true) };
            if (GetForegroundWindow() != window) return false;
            var sent = SendInput(4, events, Marshal.SizeOf<Input>());
            if (sent is > 0 and < 4) SendInput(2, events[2..], Marshal.SizeOf<Input>());
            return sent == 4;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int Size, Flags;
            public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }

        // The native INPUT union is sized by MOUSEINPUT, even when type is INPUT_KEYBOARD.
        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            private uint _type;
            private Union _union;
            public static Input Key(ushort code, bool isUp = false) => new() { _type = 1, _union = new Union { Key = code, Flags = isUp ? 2u : 0 } };
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct Union
        {
            [FieldOffset(0)] public ushort Key;
            [FieldOffset(4)] public uint Flags;
            [FieldOffset(0)] private MouseInput _size;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            private int _x, _y, _data, _flags, _time;
            private nuint _info;
        }

        [DllImport("user32")] private static extern nint GetForegroundWindow();
        [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
        [DllImport("user32")] private static extern bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);
        [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
        [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    }

    private sealed class X11Target(nint display, nuint focus) : PasteTarget
    {
        private const string X11 = "libX11.so.6";
        private nint _display = display;

        public static X11Target? CaptureFocus()
        {
            var display = XOpenDisplay(0);
            if (display == 0) return null;
            XGetInputFocus(display, out var focus, out _);
            if (focus > 1) return new(display, focus);
            XCloseDisplay(display);
            return null;
        }

        protected override bool TryRestore() => true; // Let the window manager restore its own focus stack.

        protected override bool IsReady()
        {
            XGetInputFocus(_display, out var current, out _);
            if (current != focus) return false;
            return XQueryPointer(_display, XDefaultRootWindow(_display), out _, out _, out _, out _, out _, out _, out var mask) != 0 && (mask & 0x4d) == 0;
        }

        protected override bool SendPaste()
        {
            var ctrl = XKeysymToKeycode(_display, 0xffe3);
            var letter = XKeysymToKeycode(_display, 0x76);
            if (ctrl == 0 || letter == 0 || !IsReady()) return false;
            var ok = XTestFakeKeyEvent(_display, ctrl, 1, 0) != 0;
            ok &= XTestFakeKeyEvent(_display, letter, 1, 0) != 0;
            ok &= XTestFakeKeyEvent(_display, letter, 0, 0) != 0;
            ok &= XTestFakeKeyEvent(_display, ctrl, 0, 0) != 0;
            XFlush(_display);
            return ok;
        }

        public override void Dispose()
        {
            if (_display != 0) XCloseDisplay(_display);
            _display = 0;
        }

        [DllImport(X11)] private static extern nint XOpenDisplay(nint name);
        [DllImport(X11)] private static extern int XCloseDisplay(nint display);
        [DllImport(X11)] private static extern int XFlush(nint display);
        [DllImport(X11)] private static extern nuint XDefaultRootWindow(nint display);
        [DllImport(X11)] private static extern int XGetInputFocus(nint display, out nuint focus, out int revert);
        [DllImport(X11)] private static extern byte XKeysymToKeycode(nint display, nuint symbol);
        [DllImport(X11)] private static extern int XQueryPointer(nint display, nuint window, out nuint root, out nuint child, out int x, out int y, out int wx, out int wy, out uint mask);
        [DllImport("libXtst.so.6")] private static extern int XTestFakeKeyEvent(nint display, uint key, int press, nuint delay);
    }
}

using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Threading;
using Posyra.Framelet.Platform;

namespace Posyra.Framelet.Proof;

/// <summary>Opt-in macOS integration check. No global keystrokes, clipboard reads or screen capture.</summary>
internal static class MacShortcutChecks
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    public static void Run(Action<bool, string> check)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Use a macOS desktop session.");
        // Load AppKit on the process main thread without presenting a window or activating this process.
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        var app = Apple.Send(Apple.objc_getClass("NSApplication"), "sharedApplication");
        if (app == 0) throw new InvalidOperationException("AppKit is not available.");
        Key[] keys = [Key.F1, Key.F2, Key.F3];
        var invoked = new List<Key>();
        using (var bindings = new MacKeys())
        {
            foreach (var key in keys)
            {
                check(bindings.TryRegister(key, () => invoked.Add(key)), $"Carbon accepts {key} on this desktop");
                check(!bindings.TryRegister(key, () => { }), $"duplicate {key} is rejected");
            }
            // Deliver events to this process's target only. They cannot type into another application.
            foreach (var key in keys) Raise(key, 0x46724C74);
            Raise(Key.F1, 0x4F746872);
            Dispatcher.UIThread.RunJobs();
            check(invoked.SequenceEqual(keys), "only our three hotkey IDs reach the dispatcher in order");
        }
        using var next = new MacKeys();
        foreach (var key in keys) check(next.TryRegister(key, () => { }), $"{key} can be reacquired after disposal");
    }

    private static void Raise(Key key, uint signature)
    {
        if (CreateEvent(0, 0x6b657962, 5, 0, 0, out var ev) != 0) throw new InvalidOperationException("CreateEvent failed.");
        try
        {
            var value = new HotKeyId(signature, (uint)key);
            if (SetEventParameter(ev, 0x2d2d2d2d, 0x686b6964, 8, in value) != 0)
                throw new InvalidOperationException("SetEventParameter failed.");
            SendEventToEventTarget(ev, GetApplicationEventTarget());
        }
        finally { ReleaseEvent(ev); }
    }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct HotKeyId(uint Signature, uint Id);
    [DllImport(Carbon)] private static extern nint GetApplicationEventTarget();
    [DllImport(Carbon)] private static extern int CreateEvent(nint allocator, uint evClass, uint kind, double when, uint attributes, out nint ev);
    [DllImport(Carbon)] private static extern int SetEventParameter(nint ev, uint name, uint type, uint count, in HotKeyId key);
    [DllImport(Carbon)] private static extern int SendEventToEventTarget(nint ev, nint target);
    [DllImport(Carbon)] private static extern void ReleaseEvent(nint ev);
}

using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Posyra.Framelet.Platform;

/// <summary>Only discrete, unmodified function keys go through native registration.</summary>
internal interface IFunctionKeys : IDisposable
{
    bool TryRegister(Key key, Action action);
}

/// <summary>Use the prewarmed host HWND. Consume only WM_HOTKEY messages with our allocated atom.</summary>
internal sealed class WindowsKeys : IFunctionKeys
{
    private readonly Window _window;
    private readonly nint _handle;
    private readonly Dictionary<ushort, Action> _handlers = [];

    public WindowsKeys(Window window)
    {
        _window = window;
        _handle = window.TryGetPlatformHandle()?.Handle ?? 0;
        if (_handle == 0) throw new InvalidOperationException("No window handle for hotkeys.");
        Win32Properties.AddWndProcHookCallback(window, Handle);
    }

    public bool TryRegister(Key key, Action action)
    {
        if (key is < Key.F1 or >= Key.F12) return false; // F12 is reserved by the Windows debugger.
        var id = GlobalAddAtomW($"posyra.framelet.{Environment.ProcessId}.{key}.{Guid.NewGuid():N}");
        if (id == 0) return false;
        if (!RegisterHotKey(_handle, id, 0x4000, (uint)(0x70 + key - Key.F1)))
        {
            GlobalDeleteAtom(id);
            return false;
        }
        _handlers.Add(id, action);
        return true;
    }

    private nint Handle(nint window, uint msg, nint id, nint data, ref bool handled)
    {
        if (window == _handle && msg == 0x0312 && _handlers.TryGetValue((ushort)id, out var action))
        {
            handled = true;
            Dispatcher.UIThread.Post(action);
        }
        return 0;
    }

    public void Dispose()
    {
        Win32Properties.RemoveWndProcHookCallback(_window, Handle);
        foreach (var id in _handlers.Keys)
        {
            UnregisterHotKey(_handle, id);
            GlobalDeleteAtom(id);
        }
        _handlers.Clear();
    }

    [DllImport("user32")] private static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint key);
    [DllImport("user32")] private static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern ushort GlobalAddAtomW(string value);
    [DllImport("kernel32")] private static extern ushort GlobalDeleteAtom(ushort atom);
}

/// <summary>Carbon hot-key events are delivered by the application event loop and require no keyboard monitoring.</summary>
internal sealed class MacKeys : IFunctionKeys
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const uint Signature = 0x46724C74; // FrLt
    private const int NotHandled = -9874;
    private static ReadOnlySpan<uint> Codes => [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111];
    private readonly Dictionary<uint, (nint Reference, Action Callback)> _actions = [];
    private readonly nint _target;
    private readonly EventHandlerProc _proc;
    private nint _handler;

    public MacKeys()
    {
        Dispatcher.UIThread.VerifyAccess();
        _target = GetApplicationEventTarget();
        _proc = OnPressed;
        var type = new EventType(0x6b657962, 5); // 'keyb', kEventHotKeyPressed
        if (_target == 0 || InstallEventHandler(_target, _proc, 1, in type, 0, out _handler) != 0)
            throw new InvalidOperationException("Could not install a macOS hotkey event handler.");
    }

    public bool TryRegister(Key key, Action action)
    {
        if (key is < Key.F1 or > Key.F12 || _handler == 0 || _actions.ContainsKey((uint)key)) return false;
        var id = new HotKeyId(Signature, (uint)key);
        if (RegisterEventHotKey(Codes[key - Key.F1], 0, id, _target, 0, out var reference) != 0) return false;
        _actions.Add(id.Id, (reference, action));
        return true;
    }

    private int OnPressed(nint next, nint ev, nint state)
    {
        // kEventParamDirectObject = '----', typeEventHotKeyID = 'hkid'. Never consume another app extension's IDs.
        if (GetEventParameter(ev, 0x2d2d2d2d, 0x686b6964, 0, 8, 0, out var key) != 0 ||
            key.Signature != Signature || !_actions.TryGetValue(key.Id, out var binding)) return NotHandled;
        Dispatcher.UIThread.Post(binding.Callback);
        return 0;
    }

    public void Dispose()
    {
        foreach (var item in _actions.Values) UnregisterEventHotKey(item.Reference);
        _actions.Clear();
        if (_handler != 0) RemoveEventHandler(_handler);
        _handler = 0;
        GC.KeepAlive(_proc);
    }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct EventType(uint Class, uint Kind);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct HotKeyId(uint Signature, uint Id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int EventHandlerProc(nint next, nint ev, nint state);
    [DllImport(Carbon)] private static extern nint GetApplicationEventTarget();
    [DllImport(Carbon)] private static extern int InstallEventHandler(nint target, EventHandlerProc proc, uint count, in EventType types, nint data, out nint handle);
    [DllImport(Carbon)] private static extern int RemoveEventHandler(nint handler);
    [DllImport(Carbon)] private static extern int GetEventParameter(nint ev, uint name, uint type, nint actualType, uint size, nint actualSize, out HotKeyId result);
    [DllImport(Carbon)] private static extern int RegisterEventHotKey(uint code, uint modifiers, HotKeyId key, nint target, uint options, out nint reference);
    [DllImport(Carbon)] private static extern int UnregisterEventHotKey(nint reference);
}

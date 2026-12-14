using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Threading;

namespace Posyra.Framelet.Platform;

/// <summary>Private XCB connection. Checked grabs report conflicts without replacing Xlib's process-wide error handler.</summary>
internal sealed class X11Keys : IFunctionKeys
{
    private const string Xcb = "libxcb.so.1";
    private readonly nint _connection;
    private readonly uint _root;
    private readonly Dictionary<Key, byte> _codes = [];
    private readonly Dictionary<byte, Action> _actions = [];
    private readonly DispatcherTimer _poll = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
    private ushort[] _masks = [0, 2];
    private bool _isDisposed;

    public X11Keys()
    {
        _connection = xcb_connect(0, out var screen);
        if (_connection == 0) throw new InvalidOperationException("No X11 connection.");
        try
        {
            if (xcb_connection_has_error(_connection) != 0) throw new InvalidOperationException("Cannot open X11 display.");
            var setup = xcb_get_setup(_connection);
            var roots = xcb_setup_roots_iterator(setup);
            for (var i = 0; i < screen && roots.Remaining > 0; i++) xcb_screen_next(ref roots);
            if (roots.Remaining <= 0 || roots.Data == 0) throw new InvalidOperationException("No X11 root window.");
            _root = (uint)Marshal.ReadInt32(roots.Data);
            ReadKeyboard(Marshal.ReadByte(setup, 34), Marshal.ReadByte(setup, 35));
            _poll.Tick += Poll;
        }
        catch
        {
            xcb_disconnect(_connection);
            throw;
        }
    }

    private void ReadKeyboard(byte min, byte max)
    {
        if (min == 0 || max < min) throw new InvalidOperationException("Invalid XKB keycode range.");
        var cookie = xcb_get_keyboard_mapping(_connection, min, (byte)(max - min + 1));
        var map = xcb_get_keyboard_mapping_reply(_connection, cookie, 0);
        if (map == 0) throw new InvalidOperationException("No XKB keyboard map.");
        var locks = new HashSet<byte>();
        try
        {
            var stride = Marshal.ReadByte(map, 1) * 4;
            if (stride == 0) return;
            for (var code = (int)min; code <= max; code++)
            {
                var symbol = Marshal.ReadInt32(map, 32 + (code - min) * stride);
                if (symbol is >= 0xffbe and <= 0xffc9) _codes.TryAdd(Key.F1 + (symbol - 0xffbe), (byte)code);
                if (symbol is 0xff7f or 0xff14) locks.Add((byte)code); // Num Lock and Scroll Lock
            }
        }
        finally { free(map); }
        var modifiers = xcb_get_modifier_mapping_reply(_connection, xcb_get_modifier_mapping(_connection), 0);
        if (modifiers == 0) return;
        try
        {
            var columns = Marshal.ReadByte(modifiers, 1);
            for (var group = 3; group < 8; group++)
            {
                var offset = 32 + group * columns;
                if (!Enumerable.Range(0, columns).Any(i => locks.Contains(Marshal.ReadByte(modifiers, offset + i)))) continue;
                _masks = [.. _masks, .. _masks.Select(m => (ushort)(m | (1 << group)))];
            }
        }
        finally { free(modifiers); }
    }

    public bool TryRegister(Key key, Action action)
    {
        if (!_codes.TryGetValue(key, out var code) || _actions.ContainsKey(code)) return false;
        foreach (var mask in _masks)
        {
            var request = xcb_grab_key_checked(_connection, 0, _root, mask, code, 1, 1);
            var error = xcb_request_check(_connection, request);
            if (error == 0 && xcb_connection_has_error(_connection) == 0) continue;
            if (error != 0) free(error);
            // A partially granted set must not keep consuming this key with an alternate lock state.
            xcb_ungrab_key(_connection, code, _root, 0x8000);
            xcb_flush(_connection);
            return false;
        }
        _actions.Add(code, action);
        _poll.Start();
        return true;
    }

    private void Poll(object? sender, EventArgs args)
    {
        for (var i = 0; i < 32 && !_isDisposed; i++)
        {
            var ev = xcb_poll_for_event(_connection);
            if (ev == 0) return;
            try
            {
                if (Marshal.ReadByte(ev) == 2 && _actions.TryGetValue(Marshal.ReadByte(ev, 1), out var action))
                    Dispatcher.UIThread.Post(action);
            }
            finally { free(ev); }
        }
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _poll.Stop();
        _poll.Tick -= Poll;
        _actions.Clear();
        xcb_disconnect(_connection); // Closing our connection releases every passive grab atomically.
    }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct ScreenIterator(nint Data, int Remaining, int Index);
    [DllImport(Xcb)] private static extern nint xcb_connect(nint name, out int screen);
    [DllImport(Xcb)] private static extern int xcb_connection_has_error(nint connection);
    [DllImport(Xcb)] private static extern nint xcb_get_setup(nint connection);
    [DllImport(Xcb)] private static extern ScreenIterator xcb_setup_roots_iterator(nint setup);
    [DllImport(Xcb)] private static extern void xcb_screen_next(ref ScreenIterator roots);
    [DllImport(Xcb)] private static extern uint xcb_get_keyboard_mapping(nint connection, byte first, byte count);
    [DllImport(Xcb)] private static extern nint xcb_get_keyboard_mapping_reply(nint connection, uint cookie, nint error);
    [DllImport(Xcb)] private static extern uint xcb_get_modifier_mapping(nint connection);
    [DllImport(Xcb)] private static extern nint xcb_get_modifier_mapping_reply(nint connection, uint cookie, nint error);
    [DllImport(Xcb)] private static extern uint xcb_grab_key_checked(nint connection, byte ownerEvents, uint root, ushort modifiers, byte key, byte pointer, byte keyboard);
    [DllImport(Xcb)] private static extern uint xcb_ungrab_key(nint connection, byte key, uint root, ushort modifiers);
    [DllImport(Xcb)] private static extern nint xcb_request_check(nint connection, uint request);
    [DllImport(Xcb)] private static extern int xcb_flush(nint connection);
    [DllImport(Xcb)] private static extern nint xcb_poll_for_event(nint connection);
    [DllImport(Xcb)] private static extern void xcb_disconnect(nint connection);
    [DllImport("libc")] private static extern void free(nint pointer);
}

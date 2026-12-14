using System.Runtime.InteropServices;

namespace Posyra.Framelet.Platform;

/// <summary>
/// XFixes notifies this private XCB connection when the CLIPBOARD owner changes or
/// reasserts its selection. Never watch PRIMARY or request data just to detect changes.
/// Without the extension the caller uses rate-limited polling.
/// </summary>
internal sealed class X11Clipboard : IDisposable
{
    private const string Xcb = "libxcb.so.1";
    private const string Fixes = "libxcb-xfixes.so.0";
    private nint _connection;
    private byte _event;
    private uint _clipboard;
    private long _revision;

    public static X11Clipboard? Open()
    {
        var monitor = new X11Clipboard();
        try
        {
            if (monitor.Connect()) return monitor;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        monitor.Dispose();
        return null;
    }

    private bool Connect()
    {
        _connection = xcb_connect(0, out var screen);
        if (_connection == 0 || xcb_connection_has_error(_connection) != 0) return false;
        var roots = xcb_setup_roots_iterator(xcb_get_setup(_connection));
        for (var i = 0; i < screen && roots.Remaining > 0; i++) xcb_screen_next(ref roots);
        if (roots.Remaining <= 0 || roots.Data == 0) return false;
        var root = (uint)Marshal.ReadInt32(roots.Data);
        var extension = xcb_query_extension_reply(_connection, xcb_query_extension(_connection, 6, "XFIXES"), 0);
        if (extension == 0) return false;
        try
        {
            if (Marshal.ReadByte(extension, 8) == 0) return false;
            _event = Marshal.ReadByte(extension, 10); // SelectionNotify is the first XFixes event.
        }
        finally { free(extension); }
        var version = xcb_xfixes_query_version_reply(_connection, xcb_xfixes_query_version(_connection, 1, 0), 0);
        if (version == 0) return false;
        try { if (Marshal.ReadInt32(version, 8) < 1) return false; }
        finally { free(version); }
        var atom = xcb_intern_atom_reply(_connection, xcb_intern_atom(_connection, 0, 9, "CLIPBOARD"), 0);
        if (atom == 0) return false;
        try { _clipboard = (uint)Marshal.ReadInt32(atom, 8); }
        finally { free(atom); }
        if (_clipboard == 0) return false;
        var request = xcb_xfixes_select_selection_input_checked(_connection, root, _clipboard, 1 | 2 | 4);
        var error = xcb_request_check(_connection, request);
        if (error != 0) { free(error); return false; }
        return xcb_connection_has_error(_connection) == 0;
    }

    public long? Read()
    {
        if (_connection == 0) return null;
        for (var i = 0; i < 1024; i++)
        {
            var ev = xcb_poll_for_event(_connection);
            if (ev == 0) break;
            try
            {
                if (Marshal.ReadByte(ev) == _event && (uint)Marshal.ReadInt32(ev, 12) == _clipboard) _revision++;
            }
            finally { free(ev); }
        }
        return xcb_connection_has_error(_connection) == 0 ? _revision : null;
    }

    public void Synchronize()
    {
        if (_connection == 0) return;
        // Round-trip only after our own writes. Process queued owner notifications
        // before the paste receipt is issued, without fetching the selection content.
        var reply = xcb_get_selection_owner_reply(_connection, xcb_get_selection_owner(_connection, _clipboard), 0);
        if (reply != 0) free(reply);
    }

    public void Dispose()
    {
        if (_connection == 0) return;
        xcb_disconnect(_connection);
        _connection = 0;
    }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct ScreenIterator(nint Data, int Remaining, int Index);
    [DllImport(Xcb)] private static extern nint xcb_connect(nint name, out int screen);
    [DllImport(Xcb)] private static extern int xcb_connection_has_error(nint connection);
    [DllImport(Xcb)] private static extern nint xcb_get_setup(nint connection);
    [DllImport(Xcb)] private static extern ScreenIterator xcb_setup_roots_iterator(nint setup);
    [DllImport(Xcb)] private static extern void xcb_screen_next(ref ScreenIterator roots);
    [DllImport(Xcb)] private static extern uint xcb_query_extension(nint connection, ushort length, string name);
    [DllImport(Xcb)] private static extern nint xcb_query_extension_reply(nint connection, uint cookie, nint error);
    [DllImport(Xcb)] private static extern uint xcb_intern_atom(nint connection, byte mustExist, ushort length, string name);
    [DllImport(Xcb)] private static extern nint xcb_intern_atom_reply(nint connection, uint cookie, nint error);
    [DllImport(Xcb)] private static extern uint xcb_get_selection_owner(nint connection, uint selection);
    [DllImport(Xcb)] private static extern nint xcb_get_selection_owner_reply(nint connection, uint cookie, nint error);
    [DllImport(Fixes)] private static extern uint xcb_xfixes_query_version(nint connection, uint major, uint minor);
    [DllImport(Fixes)] private static extern nint xcb_xfixes_query_version_reply(nint connection, uint cookie, nint error);
    [DllImport(Fixes)] private static extern uint xcb_xfixes_select_selection_input_checked(nint connection, uint window, uint selection, uint eventMask);
    [DllImport(Xcb)] private static extern nint xcb_request_check(nint connection, uint cookie);
    [DllImport(Xcb)] private static extern nint xcb_poll_for_event(nint connection);
    [DllImport(Xcb)] private static extern void xcb_disconnect(nint connection);
    [DllImport("libc")] private static extern void free(nint pointer);
}

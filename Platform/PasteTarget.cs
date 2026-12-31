using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.VisualTree;
using Everywhere.Chat;
using Everywhere.Views;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Platform;

internal readonly record struct PasteCapture(PasteTarget? Target, bool NeedsAccessibility = false);

/// <summary>
/// Holds only the identity of the focus that preceded the chooser. Never reads field contents.
/// An explicit selection permits one checked local edit or one external paste gesture.
/// </summary>
internal abstract class PasteTarget : IDisposable
{
    public static async Task<PasteCapture> CaptureAsync(IChatContextManager? chats = null, bool allowExternal = true)
    {
        try
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.Windows.FirstOrDefault(w => w.IsActive) is { } owner &&
                owner.FocusManager?.GetFocusedElement() is Control focus)
            {
                // The host can route a normal paste directly, including image attachments, without
                // synthetic keystrokes or Accessibility permission for its own text editors.
                return new(ForEditor(owner, focus, chats));
            }
            if (!allowExternal) return default;
            if (OperatingSystem.IsMacOS()) return await MacTarget.CaptureFocusAsync();
            if (OperatingSystem.IsWindows()) return new(WindowsTarget.CaptureFocus());
            if (OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) &&
                !string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase))
                return new(X11Target.CaptureFocus());
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        return default;
    }

    internal static PasteTarget? ForEditor(Window owner, Control focus, IChatContextManager? chats = null)
    {
        if (focus is TextBox { IsReadOnly: false, PasswordChar: '\0' } text) return new EditorTarget(owner, text, (owner as ChatWindow)?.ViewModel.ChatContextManager);
        if ((focus as ChatTextEditor ?? focus.FindAncestorOfType<ChatTextEditor>()) is { IsComposing: false } editor)
            return new EditorTarget(owner, editor, (owner as ChatWindow)?.ViewModel.ChatContextManager ?? chats);
        return null;
    }

    public async Task<bool> PasteAsync(Func<bool> isClipboardCurrent, Func<CancellationToken, Task<bool>> verifyContent,
        CancellationToken token, bool allowRestore = true, Clip? item = null, IServiceProvider? services = null)
    {
        const int budget = 1250;
        var deadline = Environment.TickCount64 + budget;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(budget);
        var ct = timeout.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!isClipboardCurrent() || allowRestore && !TryRestore()) return false;
            var delay = 8;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (Environment.TickCount64 >= deadline || !isClipboardCurrent() || !CanWait()) return false;
                var focus = ReadyForVerification() ? await MatchesFocusAsync(ct) : null;
                if (focus == false) return false;
                if (focus == true)
                {
                    if (!await verifyContent(ct).WaitAsync(ct)) return false;
                    ct.ThrowIfCancellationRequested();
                    // Recheck after asynchronous clipboard and accessibility calls. Once dispatched,
                    // an operation is never retried, even when the application gives no acknowledgement.
                    if (!isClipboardCurrent() || !IsReady()) return false;
                    var confirmed = await MatchesFocusAsync(ct);
                    ct.ThrowIfCancellationRequested();
                    if (confirmed == false) return false;
                    if (confirmed == true)
                    {
                        bool Current() => !ct.IsCancellationRequested && Environment.TickCount64 < deadline && isClipboardCurrent() && IsReady();
                        return Current() && await SendVerifiedAsync(item, services, Current, verifyContent, ct);
                    }
                    // A transiently unavailable second focus read can settle within the same
                    // deadline. Both the clipboard and the destination must be verified again.
                }
                if (Environment.TickCount64 >= deadline) return false;
                await Task.Delay(delay, ct);
                delay = Math.Min(48, delay + 8);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested) { return false; }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException or UserNotice)) { return false; }
    }

    public virtual Window? Owner => null;
    public virtual void ResumeEditor() { }
    protected abstract bool TryRestore();
    protected virtual bool CanWait() => true;
    protected virtual bool ReadyForVerification() => IsReady();
    protected abstract bool IsReady();
    // A timeout/no focused control can be transient. A different concrete field invalidates
    // the request immediately, even if the user later navigates back to the original one.
    protected virtual ValueTask<bool?> MatchesFocusAsync(CancellationToken token) => ValueTask.FromResult<bool?>(true);
    protected virtual ValueTask<bool> SendVerifiedAsync(Clip? item, IServiceProvider? services, Func<bool> current,
        Func<CancellationToken, Task<bool>> verifyContent, CancellationToken token) => ValueTask.FromResult(SendPaste());
    protected virtual bool SendPaste() => false;
    public virtual void Dispose() { }

    private sealed class EditorTarget(Window owner, Control editor, IChatContextManager? chats) : PasteTarget
    {
        // Full chat and companion editors can reuse one control for a different conversation
        // or a message edit without ever moving keyboard focus.
        public override Window Owner => owner;
        private readonly EditorPosition _position = new(editor);
        private readonly DraftDestination? _draft = chats is null ? null : DraftDestination.Capture(chats);
        private bool SameDraft() => chats is null || _draft?.IsCurrent(chats) is true;
        protected override bool TryRestore() => owner.IsVisible && editor.IsAttachedToVisualTree();
        protected override bool CanWait() => owner.IsVisible && editor.IsEffectivelyEnabled && editor.IsEffectivelyVisible &&
            TopLevel.GetTopLevel(editor) == owner && SameDraft() && _position.IsCurrent &&
            (!owner.IsActive || editor.IsKeyboardFocusWithin || owner.FocusManager?.GetFocusedElement() is null) &&
            (!_focusChecked || !editor.IsKeyboardFocusWithin || _position.Matches);
        private bool _focusChecked;
        private bool Editable => _position.IsWritable && editor is not TextBox { IsReadOnly: true } and not TextBox { PasswordChar: not '\0' }
            and not ChatTextEditor { IsComposing: true };
        public override void ResumeEditor()
        {
            if (!_focusChecked && owner.IsActive && Editable && CanWait())
            {
                _focusChecked = true;
                // Closing an owned picker can leave its active parent with no logical focus.
                // Never retake focus from another control, nor repeat this after an async check.
                if (!editor.IsKeyboardFocusWithin && owner.FocusManager?.GetFocusedElement() is null)
                {
                    if (editor is ChatTextEditor composer) composer.Focus();
                    else editor.Focus();
                    _position.RestoreAfterBlur();
                }
            }
        }
        protected override bool ReadyForVerification()
        {
            ResumeEditor();
            return IsReady();
        }
        protected override bool IsReady() => owner.IsActive && editor.IsKeyboardFocusWithin && Editable && CanWait() && _position.Matches;
        protected override async ValueTask<bool> SendVerifiedAsync(Clip? item, IServiceProvider? services, Func<bool> current,
            Func<CancellationToken, Task<bool>> verifyContent, CancellationToken token)
        {
            // Never ask the editor to asynchronously read the clipboard a second time. That
            // would apply a later owner's payload to whatever selection exists at that time.
            if (item?.Text is { Length: > 0 } text)
            {
                if (editor is ChatTextEditor composer) return _position.Commit(composer, text, current);
                if (editor is not TextBox box) return false;
                var pasting = new RoutedEventArgs(TextBox.PastingFromClipboardEvent, box);
                box.RaiseEvent(pasting);
                if (pasting.Handled || !current()) return false;
                _position.CheckTextLimit(box, text);
                var input = new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text };
                box.RaiseEvent(input);
                return input.Handled;
            }
            if (item is not { Kind: ClipKind.Image, Png: { } png } || _draft is null || services is null ||
                editor is not ChatTextEditor chat || (owner is ChatWindow window
                    ? window.FindControl<ChatInputArea>("ChatInputArea")?.TextEditor != chat
                    : AutomationProperties.GetAutomationId(chat) != "Chatlet.Editor")) return false;
            await _draft.PasteImageAsync(services, png, token, current, verifyContent);
            return true;
        }
        public override void Dispose() => _position.Dispose();
    }

    private sealed class MacTarget(int pid, nint focused) : PasteTarget
    {
        private const string Apps = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
        private const string Core = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        private nint _focused = focused;
        private static int Foreground => (int)Apple.Send(Apple.Send(Apple.Send(Apple.objc_getClass("NSWorkspace"), "sharedWorkspace"),
            "frontmostApplication"), "processIdentifier");

        public static async Task<PasteCapture> CaptureFocusAsync()
        {
            var pid = Foreground;
            if (pid <= 0 || pid == Environment.ProcessId) return default;
            // Accessibility IPC may block for a slow application. Only AppKit work stays on the UI thread.
            var (allowed, focus) = await Task.Run(() => AXIsProcessTrusted() && CGPreflightPostEventAccess()
                ? (true, Focus(pid)) : (false, (nint)0));
            if (!allowed) return new(null, NeedsAccessibility: true);
            if (focus == 0) return default;
            if (Foreground == pid || Foreground == Environment.ProcessId) return new(new MacTarget(pid, focus));
            CFRelease(focus);
            return default;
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

        protected override bool CanWait() => Foreground == pid || Foreground == Environment.ProcessId;
        protected override bool IsReady() => Foreground == pid && (CGEventSourceFlagsState(0) & 0x1e0000) == 0;
        protected override ValueTask<bool?> MatchesFocusAsync(CancellationToken token) => new(Task.Run<bool?>(() =>
        {
            var now = Focus(pid);
            if (now == 0) return null;
            try { return _focused != 0 && CFEqual(_focused, now); }
            finally { CFRelease(now); }
        }, token));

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
            if (target != process || current != 0 && owner != Environment.ProcessId) return false;
            if (current != 0) SetForegroundWindow(window);
            return true; // Windows may finish restoring focus after the window has closed.
        }

        protected override bool CanWait()
        {
            var active = GetForegroundWindow();
            if (active == 0 || active == window) return true;
            GetWindowThreadProcessId(active, out var owner);
            return owner == Environment.ProcessId;
        }

        protected override bool IsReady()
        {
            return GetForegroundWindow() == window && !IsDown(0x10) && !IsDown(0x11) && !IsDown(0x12) && !IsDown(0x5b) && !IsDown(0x5c);
        }

        protected override ValueTask<bool?> MatchesFocusAsync(CancellationToken token)
        {
            var thread = GetWindowThreadProcessId(window, out var pid);
            if (pid != process) return ValueTask.FromResult<bool?>(false);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
            return ValueTask.FromResult<bool?>(GetGUIThreadInfo(thread, ref info) && info.Focus != 0 ? info.Focus == control : null);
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

        protected override bool CanWait()
        {
            XGetInputFocus(_display, out var current, out _);
            return current <= 1 || current == focus; // None and PointerRoot can be transitional.
        }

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

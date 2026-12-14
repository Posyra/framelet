using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using Everywhere.Configuration;
using Everywhere.Interop;
using Everywhere.Modding.DevHost;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Services;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Platform;

internal enum Command { Capture, Ask, Pin, PasteHistory, PinHistory, TogglePins, Repeat, Scroll }
internal enum BindingState { Off, Invalid, Duplicate, Reserved, Native, Host, Fallback, Failed, Pending, Declined, Portal, Isolated }
internal readonly record struct BindingInfo(Command Command, string Label, BindingState State)
{
    public bool HasProblem => State is BindingState.Invalid or BindingState.Duplicate or BindingState.Reserved or BindingState.Failed or BindingState.Declined;
    public string Explanation => State switch
    {
        BindingState.Off => Of("已关闭", "Disabled"),
        BindingState.Invalid => Of("格式无效", "Invalid shortcut"),
        BindingState.Duplicate => Of("与另一个操作重复", "Already in use by Framelet"),
        BindingState.Reserved => Of("与宿主快捷键冲突", "Reserved by Everywhere"),
        BindingState.Native => Of("系统已注册", "Registered"),
        BindingState.Host => Of("已交给宿主注册", "Requested via host"),
        BindingState.Fallback => Of("功能键不可用，改用组合键", "Function key unavailable, using a chord"),
        BindingState.Failed => Of("无法注册，可在设置中改键", "Unavailable, change in settings"),
        BindingState.Pending => Of("等待桌面授权", "Waiting for desktop approval"),
        BindingState.Declined => Of("桌面未授权", "Not granted"),
        BindingState.Portal => Of("由系统分配，请以桌面设置为准", "Assigned by the desktop"),
        _ => Of("隔离环境，未注册", "Isolated host, no system registration")
    };
}

internal sealed class Shortcuts(IServiceProvider services, FrameletSettings settings, Action<Command> invoke) : IAsyncDisposable
{
    public IReadOnlyDictionary<Command, BindingInfo> Bindings => _bindings;
    public event Action? Changed;

    private readonly Dictionary<Command, BindingInfo> _bindings = [];
    private readonly List<IDisposable> _leases = [];
    private readonly List<Task> _pending = [];
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(460) };
    private CancellationTokenSource? _current;
    private IFunctionKeys? _native;
    private PortalKeys? _portal;
    private bool _isDisposed;
    private long _lastPress;
    private Command? _lastCommand;

    public static string Title(Command action) => action switch
    {
        Command.Capture => Of("截图标注", "Capture"), Command.Ask => Of("截图提问", "Ask with a capture"),
        Command.Pin => Of("贴出剪贴板", "Pin clipboard"), Command.PasteHistory => Of("历史粘贴", "Paste from history"),
        Command.PinHistory => Of("历史贴图", "Pin from history"), Command.TogglePins => Of("切换全部贴图", "Toggle pins"),
        Command.Repeat => Of("重截上次区域", "Recapture region"), _ => Of("滚动长截图", "Scrolling capture")
    };

    public static Dictionary<Command, string> Preferences(FrameletSettings s) => new()
    {
        [Command.Capture] = s.CaptureKey, [Command.Ask] = s.AskKey, [Command.Pin] = s.PinKey,
        [Command.PasteHistory] = s.PasteHistoryKey, [Command.PinHistory] = s.PinHistoryKey,
        [Command.TogglePins] = s.ToggleKey, [Command.Repeat] = s.RepeatKey, [Command.Scroll] = s.ScrollKey
    };

    public static KeyboardShortcut? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 64 || text.Any(char.IsControl)) return null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length > 5 || !Enum.TryParse<Key>(parts[^1], true, out var key) || !Enum.IsDefined(key) ||
            key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin ||
            !parts[^1].All(char.IsAsciiLetterOrDigit) || !char.IsLetter(parts[^1][0])) return null;
        var mods = KeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            var flag = part.ToLowerInvariant() switch
            {
                "command" or "cmd" or "meta" or "win" or "super" => KeyModifiers.Meta,
                "ctrl" or "control" => KeyModifiers.Control,
                "shift" => KeyModifiers.Shift,
                "alt" or "option" or "opt" => KeyModifiers.Alt,
                _ => KeyModifiers.None
            };
            if (flag == KeyModifiers.None || (mods & flag) != 0) return null;
            mods |= flag;
        }
        if (key is not (>= Key.F1 and <= Key.F12) && (mods & ~KeyModifiers.Shift) == 0) return null;
        return new(key, mods);
    }

    public static string Label(KeyboardShortcut key)
    {
        if (!OperatingSystem.IsMacOS()) return key.ToString();
        var mods = key.Modifiers;
        return (mods.HasFlag(KeyModifiers.Control) ? "⌃" : "") + (mods.HasFlag(KeyModifiers.Alt) ? "⌥" : "") +
            (mods.HasFlag(KeyModifiers.Shift) ? "⇧" : "") + (mods.HasFlag(KeyModifiers.Meta) ? "⌘" : "") + key.Key;
    }

    public void Start()
    {
        _debounce.Tick += OnTick;
        foreach (var hostKey in HostKeys()) hostKey.PropertyChanged += HostKeyChanged;
        Rebind();
    }

    private CompositeKeyboardShortcut[] HostKeys()
    {
        if (services.GetService<Settings>()?.Shortcut is not { } host) return [];
        return [host.ChatWindow, host.TakeScreenshot, host.PickVisualElement];
    }

    private void HostKeyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => Dispatcher.UIThread.Post(Schedule);

    public void Schedule()
    {
        if (_isDisposed) return;
        _debounce.Stop();
        _debounce.Start();
    }

    private void OnTick(object? sender, EventArgs args)
    {
        _debounce.Stop();
        Rebind();
    }

    private void Rebind()
    {
        Release();
        _current = new CancellationTokenSource();
        var token = _current.Token;
        var isIsolated = services.GetService<ModDevHostRuntimeOptions>() is { IsDevHost: true } or { IsHeadless: true } ||
            Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime;
        var isWayland = OperatingSystem.IsLinux() && (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
            string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase));
        var reserved = HostKeys().Where(h => h.IsEnabled).SelectMany(h => new[] { h.Main, h.Alternative }).Where(k => k.IsValid).ToHashSet();
        var keys = Preferences(settings);
        var all = keys.Values.Select(Parse).OfType<KeyboardShortcut>().ToHashSet();
        var active = new HashSet<KeyboardShortcut>();
        var portal = new Dictionary<string, (Key, string, Action)>();
        var host = services.GetService<IShortcutListener>();
        foreach (var (command, userKey) in keys)
        {
            var label = userKey.Trim();
            var state = BindingState.Off;
            if (!settings.IsHotkeysEnabled || string.IsNullOrEmpty(label) ||
                (!settings.IsClipboardEnabled && command is Command.PinHistory or Command.PasteHistory)) label = "—";
            else if (Parse(label) is not { } key) state = BindingState.Invalid;
            else if (!active.Add(key)) state = BindingState.Duplicate;
            else if (reserved.Contains(key)) state = BindingState.Reserved;
            else if (isIsolated) { state = BindingState.Isolated; label = Label(key); }
            else
            {
                label = Label(key);
                void Act() => Dispatcher.UIThread.Post(() =>
                {
                    if (_isDisposed || token.IsCancellationRequested) return;
                    var now = Environment.TickCount64;
                    if (_lastCommand == command && now - _lastPress < 230) return;
                    _lastPress = now;
                    _lastCommand = command;
                    invoke(command);
                });
                if (key.IsValid) state = BindHost(host, key, Act) ? BindingState.Host : BindingState.Failed;
                else if (isWayland)
                {
                    state = BindingState.Pending;
                    portal.Add(Id(command), (key.Key, Title(command), Act));
                }
                else if (BindNative(key.Key, Act)) state = BindingState.Native;
                else
                {
                    var fallback = new KeyboardShortcut(key.Key, KeyModifiers.Control | KeyModifiers.Shift);
                    if (settings.IsFallbackEnabled && !reserved.Contains(fallback) && !all.Contains(fallback) && BindHost(host, fallback, Act))
                    {
                        label = Label(fallback);
                        state = BindingState.Fallback;
                    }
                    else state = BindingState.Failed;
                }
            }
            _bindings[command] = new(command, label, state);
        }
        Changed?.Invoke();
        if (portal.Count > 0) _pending.Add(BindPortalAsync(portal, token));
    }

    private static string Id(Command command) => "framelet_" + command.ToString().ToLowerInvariant();

    private bool BindNative(Key key, Action callback)
    {
        try
        {
            _native ??= OperatingSystem.IsMacOS() ? new MacKeys() : OperatingSystem.IsWindows() ?
                new WindowsKeys(services.GetRequiredService<ChatWindow>()) : OperatingSystem.IsLinux() ? new X11Keys() : null;
            return _native?.TryRegister(key, callback) == true;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    private bool BindHost(IShortcutListener? host, KeyboardShortcut key, Action callback)
    {
        if (host is null) return false;
        try { _leases.Add(host.Register(key, callback)); return true; }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    }

    private async Task BindPortalAsync(Dictionary<string, (Key, string, Action)> actions, CancellationToken token)
    {
        var state = BindingState.Declined;
        var bound = new HashSet<string>();
        try
        {
            _portal = new PortalKeys();
            bound = await _portal.RegisterAsync(actions, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (UnauthorizedAccessException) { }
        catch (Exception error) when (error is not OutOfMemoryException) { state = BindingState.Failed; }
        if (token.IsCancellationRequested) return;
        foreach (var (action, info) in _bindings.ToArray())
            if (info.State == BindingState.Pending) _bindings[action] = info with { State = bound.Contains(Id(action)) ? BindingState.Portal : state };
        Changed?.Invoke();
    }

    private void Release()
    {
        _current?.Cancel();
        _current?.Dispose();
        _current = null;
        foreach (var lease in _leases) lease.Dispose();
        _leases.Clear();
        _native?.Dispose();
        _native = null;
        _portal?.Dispose();
        _portal = null;
        _pending.RemoveAll(t => t.IsCompletedSuccessfully);
    }

    public ValueTask DisposeAsync()
    {
        if (_isDisposed) return ValueTask.CompletedTask;
        _isDisposed = true;
        foreach (var hostKey in HostKeys()) hostKey.PropertyChanged -= HostKeyChanged;
        _debounce.Stop();
        _debounce.Tick -= OnTick;
        Release();
        Changed = null;
        return new(Task.WhenAll(_pending));
    }
}

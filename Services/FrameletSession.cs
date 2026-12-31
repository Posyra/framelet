using System.ComponentModel;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.Interop;
using Everywhere.Modding.DevHost;
using Everywhere.ProcessIsolation.Automation;
using Everywhere.Storage;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

/// <summary>Owns one mod activation. All ingress converges on the UI dispatcher, including global hotkeys.</summary>
internal sealed partial class FrameletSession : IAsyncDisposable
{
    public FrameletSettings Settings { get; }
    public RecentImages Recent { get; }
    public PinBoard Board { get; }
    public Shortcuts Keys { get; }
    public ClipboardShelf Clipboard { get; }
    public bool CanRepeat => _last is not null;
    public bool IsCapturing => _isPicking || _scroll is not null;
    public event Action? Changed;

    private readonly IServiceProvider _services;
    private readonly ILogger _logger;
    private readonly IWindowHelper _windows;
    private readonly INativeHelper _native;
    private readonly DesktopCapture _capture;
    private readonly AskEverywhere _ask;
    private readonly CancellationTokenSource _lifetime;
    private readonly List<Task> _jobs = [];
    private readonly HashSet<EditorWindow> _editors = [];
    private readonly DispatcherTimer _expire = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly bool _isIsolated;
    private X11Clipboard? _x11Clipboard;
    private bool _triedX11;
    private Feedback? _feedback;
    private ClipboardPicker? _picker;
    private string? _historyType;
    private ScrollWindow? _scroll;
    private Region? _last;
    private FrameletImages? _images;
    private bool _isPicking, _isReading, _isStopping;
    private CancellationTokenSource? _historyRequest;
    private CancellationTokenSource? _picking;
    private WeakReference<Window>? _main;

    public FrameletSession(IServiceProvider services, FrameletSettings settings, string directory, CancellationToken stop, ILogger logger)
    {
        Dispatcher.UIThread.VerifyAccess();
        Settings = settings;
        _services = services;
        _logger = logger;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop);
        _windows = services.GetRequiredService<IWindowHelper>();
        _native = services.GetRequiredService<INativeHelper>();
        _capture = new(services.GetRequiredService<ChatVisualService>(), services.GetRequiredService<IScreenSelectionService>());
        _ask = new(services.GetRequiredService<IBlobStorage>(), services.GetRequiredService<IChatContextManager>(),
            services.GetRequiredService<IChatService>(), services.GetRequiredService<Settings>(), settings,
            services.GetService<Everywhere.AI.AssistantSpecializationResolver>(), _lifetime.Token);
        _isIsolated = services.GetService<ModDevHostRuntimeOptions>() is { IsDevHost: true } or { IsHeadless: true } ||
            Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime;
        var clipboard = services.GetService<IClipboard>() ?? services.GetRequiredService<ChatWindow>().Clipboard
            ?? throw new InvalidOperationException("Everywhere has no clipboard service.");
        Clipboard = new(clipboard, settings, directory, ReadSequence, _isIsolated ? () => false : ClipboardStamp.IsPrivate,
            () => _x11Clipboard?.Synchronize());
        Keys = new(services, settings, key => Execute(key));
        Board = new(settings, _windows, Pointer);
        Recent = new(directory, settings);
        _expire.Tick += Expire;
    }

    private long? ReadSequence()
    {
        if (_isIsolated || _isStopping) return null;
        if (!OperatingSystem.IsLinux()) return ClipboardStamp.Read();
        if (!Clipboard.IsEnabled || Clipboard.IsPaused) return null;
        if (!_triedX11 && !DesktopPortal.IsWayland)
        {
            _triedX11 = true;
            _x11Clipboard = X11Clipboard.Open();
        }
        return _x11Clipboard?.Read();
    }

    private void ResetMonitorIfPaused()
    {
        if (Clipboard.IsEnabled && !Clipboard.IsPaused) return;
        _x11Clipboard?.Dispose();
        _x11Clipboard = null;
        _triedX11 = false;
    }

    private PixelPoint? Pointer() => _isIsolated ? null : PointerLocation.Read();

    private Ui.ClientTheme? _clientTheme;

    public void Start(string? historyType = null)
    {
        _historyType = historyType;
        _clientTheme = new();
        try { _images = new FrameletImages(_services.GetRequiredService<IBlobStorage>(), Settings); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Never send a file-only prompt if a future host changes the image projection API.
            _logger.LogWarning("Native screenshot input unavailable. Using drafts only ({FailureKind}).", error.GetType().Name);
        }
        WeakReferenceMessenger.Default.Register<FrameletSession, Tuple<string, Action>, string>(this, ChatletBridge.Actions,
            static (session, request) => session.FromChatlet(request.Item1, request.Item2));
        RegisterPins();
        Settings.PropertyChanged += OptionsChanged;
        Keys.Changed += Notify;
        Board.Requested += PinRequested;
        Board.Changed += Notify;
        Recent.StorageChanged += Notify;
        Clipboard.StatusChanged += ResetMonitorIfPaused;
        Keys.Start();
        if (_isIsolated) Clipboard.Configure(); else Clipboard.Start();
        if (!_isIsolated && OperatingSystem.IsWindows())
            Dispatcher.UIThread.Post(() =>
            {
                if (!_isStopping && Settings.IsClipboardEnabled) PickerInput.PrepareWindowsHost(_windows);
            }, DispatcherPriority.ApplicationIdle);
        _expire.Start();
        Run(Recent.LoadAsync);
    }

    public void SetMain(Window? main)
    {
        if (main is not null) _main = new(main);
    }

    public AssistantLabel Assistant()
    {
        if (_images is null) return new(null, Of("图片直发不可用 · 仅草稿", "Image input unavailable · Draft only"));
        AssistantLabel Label(Everywhere.AI.CustomAssistant? item) => item is null
            ? new(null, Of("尚未选择助手", "No assistant selected"))
            : new(item.Id, item.Name ?? item.Configuration.ModelId ?? Of("未命名助手", "Untitled assistant"), _ask.ResolveVision(item));
        var global = _ask.SelectedFor(ChatTarget.New);
        var current = _ask.SelectedFor(ChatTarget.Current);
        return Label(global) with
        {
            CurrentChat = current == global ? null : Label(current),
            Choices = () => _ask.Available.Select(Label).ToArray()
        };
    }

    private void Expire(object? sender, EventArgs args)
    {
        Recent.History.Prune(DateTimeOffset.Now);
        Clipboard.History.Prune(DateTimeOffset.Now);
    }

    private void OptionsChanged(object? sender, PropertyChangedEventArgs e)
    {
        var name = e.PropertyName ?? "";
        Dispatcher.UIThread.Post(() =>
        {
            if (_isStopping) return;
            if (name.EndsWith("Key", StringComparison.Ordinal) || name is nameof(Settings.IsHotkeysEnabled) or nameof(Settings.IsFallbackEnabled) or nameof(Settings.IsClipboardEnabled))
                Keys.Schedule();
            if (name == nameof(Settings.ShowChatTools) && !Settings.ShowChatTools && _picker?.IsAttachmentMode == true)
            {
                _historyRequest?.Cancel();
                _picker.Close();
            }
            if (name == nameof(Settings.ShouldDismissClipboard)) _picker?.SetDismissal(Settings.ShouldDismissClipboard);
            if (name is nameof(Settings.IsClipboardEnabled) or nameof(Settings.ClipboardCount) or nameof(Settings.ClipboardMB) or
                nameof(Settings.ClipboardMinutes) or nameof(Settings.CanRememberImages) or nameof(Settings.CanRememberText) or nameof(Settings.IsPrivateFilterEnabled))
            {
                Clipboard.Configure();
                if (!Settings.IsClipboardEnabled)
                {
                    _historyRequest?.Cancel();
                    _picker?.Close();
                }
            }
            if (name.Contains("History", StringComparison.Ordinal)) Recent.Configure();
            Notify();
        });
    }

    private void Notify() => Changed?.Invoke();

    public void Execute(Command command, bool fromMain = false)
    {
        if (_isStopping || _lifetime.IsCancellationRequested) return;
        if (_scroll is { } scrolling && command is Command.Capture or Command.Scroll)
        {
            scrolling.Stop(true);
            return;
        }
        if (_picking is not null && command is Command.Capture or Command.Ask or Command.Scroll)
        {
            _picking.Cancel();
            return;
        }
        if (command is Command.Capture or Command.Ask or Command.Pin or Command.Scroll &&
            _editors.FirstOrDefault(e => e.IsActive || e.DesktopBounds is not null) is { } active)
        {
            active.Shortcut(command switch
            {
                Command.Ask => EditorWindow.CommandKey.Ask,
                Command.Pin => EditorWindow.CommandKey.Pin,
                Command.Scroll => EditorWindow.CommandKey.Scroll,
                _ => EditorWindow.CommandKey.Capture
            });
            return;
        }
        switch (command)
        {
            case Command.Capture: Capture(Settings.Capture, fromMain); break;
            case Command.Ask: Capture(Settings.Capture, fromMain, ask: true); break;
            case Command.Scroll: Capture(CaptureMode.Freeze, fromMain, scroll: true); break;
            case Command.Repeat: Run(token => RepeatAsync(fromMain, token)); break;
            case Command.Pin: Run(token => FromClipboardAsync(true, token)); break;
            case Command.PinHistory: Run(token => ChooseAsync(ClipAction.Pin, fromMain, token)); break;
            case Command.PasteHistory: Run(token => ChooseAsync(ClipAction.Paste, fromMain, token)); break;
            case Command.TogglePins: Board.ToggleAll(); break;
        }
    }

    public void Capture(CaptureMode mode, bool fromMain, bool ask = false, bool scroll = false, int? delay = null, PixelPoint? target = null)
    {
        if (IsCapturing || _isStopping) return;
        Run(token => CaptureAsync(mode, fromMain, ask, scroll, delay ?? Settings.DelaySeconds, token, target));
    }

    public void EditClipboard() => Run(token => FromClipboardAsync(false, token));

    public void OpenFile(Window owner) => Run(async token =>
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Of("选择要标注的图片", "Open an image to annotate"), AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Of("图片", "Images")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"] }]
        });
        if (files.Count == 0) return;
        using var file = files[0];
        await using var stream = await file.OpenReadAsync();
        var bitmap = await Files.OpenAsync(stream, token);
        Open(new(bitmap));
    });

    private async Task FromClipboardAsync(bool pin, CancellationToken token)
    {
        if (_isReading) return;
        _isReading = true;
        try
        {
            var item = await Clipboard.LatestAsync(token);
            token.ThrowIfCancellationRequested();
            if (item is null) throw new UserNotice(Of("剪贴板没有可用图片、文字或颜色。", "Copy an image, text or color first."));
            if (pin) await Board.AddAsync(item, token);
            else await EditAsync(item, false, token);
        }
        finally { _isReading = false; }
    }

    private async Task ChooseAsync(ClipAction mode, bool fromMain, CancellationToken lifetime, DraftDestination? draft = null)
    {
        if (IsCapturing) return;
        if (_picker is { IsVisible: true } open)
        {
            if (draft is null && !open.IsAttachmentMode && (fromMain || open.HasInput)) { open.ShowMode(mode); return; }
            // With outside dismissal disabled the old picker may still be visible in a new app.
            // A new shortcut must acquire that app's focus, never reuse the prior destination.
            open.Close();
        }
        if (!Settings.IsClipboardEnabled) throw new UserNotice(Of("请在设置中打开剪贴板历史。", "Enable clipboard history in settings."));
        _historyRequest?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _historyRequest = request;
        var token = request.Token;
        var shortcut = draft is null && !fromMain && !_isIsolated;
        var capture = shortcut ? PasteTarget.CaptureAsync(_services.GetService<IChatContextManager>(), Settings.ShouldPaste) : null;
        ClipboardPicker? picker = null;
        PasteCapture destination = default;
        try
        {
            var helper = shortcut && (OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()) ? _windows : null;
            picker = new ClipboardPicker(Clipboard, Settings, mode, Pointer(),
                !_isIsolated ? _services.GetService<IOverlayInputWatcher>() : null, helper);
            _picker = picker;
            // In-app targets resolve synchronously. Never block the first frame on external
            // accessibility IPC or a clipboard scan. Hold an active bubble through the handoff.
            if (capture is { IsCompletedSuccessfully: true }) destination = await capture;
            using var hold = shortcut || draft is not null ? ChatletBridge.BeginHistory() : null;
            var parent = destination.Target?.Owner ?? (draft is null ? null : _services.GetService<ChatWindow>());
            // Showing the history as an owned window can still clear Avalonia's logical focus
            // when it closes. Reuse the guarded selection restore, never its paste operation.
            using var draftFocus = draft is not null && parent is ChatWindow { IsActive: true } chat &&
                chat.FindControl<ChatInputArea>("ChatInputArea")?.TextEditor is { IsKeyboardFocusWithin: true } editor
                ? PasteTarget.ForEditor(chat, editor) : null;
            if (parent is { IsActive: true, IsVisible: true }) picker.Show(parent);
            else picker.Show();
            if (helper is null && !picker.IsActive) _windows.BringToForeground(picker);
            if (!_isIsolated && draft is null) Clipboard.RequestRefresh();
            if (capture is not null) destination = await capture;
            var choice = await picker.Completion;
            if (_picker == picker) _picker = null;
            token.ThrowIfCancellationRequested();
            // Restore local selection even after Esc, copy-only and pin. Outside clicks and
            // programmatic closes keep their new focus. External apps are never activated here.
            if (picker.ReturnToEditor) (destination.Target ?? draftFocus)?.ResumeEditor();
            if (choice is null || !Settings.IsClipboardEnabled) return;
            if (draft is not null && choice.Action != ClipAction.Copy)
            {
                if (choice.Action == ClipAction.Attach) await AddHistoryAsync(draft, choice.Item, token);
                return;
            }
            if (choice.Action == ClipAction.Pin)
            {
                await Board.AddAsync(await Clipboard.OriginalAsync(choice.Item, token), token);
                return;
            }
            var write = await Clipboard.WriteAsync(choice.Item, token);
            if (token.IsCancellationRequested) return;
            if (choice.Action == ClipAction.Paste && destination.Target is { } target && Settings.ShouldPaste)
            {
                var matches = true;
                bool Current() => !token.IsCancellationRequested && Settings.ShouldPaste && Settings.IsClipboardEnabled && Clipboard.IsCurrent(write);
                try
                {
                    if (await target.PasteAsync(Current, async ct => matches = await Clipboard.MatchesAsync(write, ct), token,
                        allowRestore: !picker.UsedDelegatedInput, item: write.Item, services: _services) || token.IsCancellationRequested) return;
                }
                catch (UserNotice notice) when (!token.IsCancellationRequested)
                {
                    Tell((matches && Clipboard.IsCurrent(write) ? Of("已复制。", "Copied. ") : "") + notice.Message, true);
                    return;
                }
                if (!matches || !Clipboard.IsCurrent(write))
                {
                    Tell(Of("剪贴板内容已改变，已取消自动粘贴。", "Clipboard changed. Auto-paste canceled."), true);
                    return;
                }
            }
            if (choice.Action == ClipAction.Paste && destination.NeedsAccessibility && Settings.ShouldPaste)
                Tell(Of("已复制，可按 ⌘V 粘贴。自动粘贴需要在「隐私与安全性 → 辅助功能」允许 Everywhere。",
                    "Copied. Press ⌘V to paste. For automatic paste, allow Everywhere in Privacy & Security → Accessibility."), true);
            else if (choice.Action == ClipAction.Paste)
                Tell(OperatingSystem.IsMacOS() ? Of("已复制，请在目标位置按 ⌘V 粘贴。", "Copied. Press ⌘V in the target field.") :
                    Of("已复制，请在目标位置按 Ctrl+V 粘贴。", "Copied. Press Ctrl+V in the target field."), true);
            else Tell(Of("已复制", "Copied"));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally
        {
            if (_historyRequest == request) _historyRequest = null;
            if (_picker == picker) _picker = null;
            if (picker is { IsVisible: true }) picker.Close();
            if (capture is not null) (await capture).Target?.Dispose();
            if (picker is not null) await picker.PreviewReady;
        }
    }

    public void Use(Clip clip, PinAction action) => Run(token => UseAsync(clip, action, token));

    public void UsePin(PinWindow window, PinAction action) => PinRequested(window, action);

    private void PinRequested(PinWindow window, PinAction action) => Run(async token =>
    {
        var clip = action == PinAction.CopyText ? window.Original : await window.GetImageAsync(token);
        await UseAsync(clip, action, token);
    });

    private async Task UseAsync(Clip clip, PinAction action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        switch (action)
        {
            case PinAction.Clone: await Board.AddAsync(await Clipboard.OriginalAsync(clip, token), token); break;
            case PinAction.Edit or PinAction.Ask: await EditAsync(clip, action == PinAction.Ask, token); break;
            case PinAction.CopyText or PinAction.Copy:
                await Clipboard.WriteAsync(clip, token);
                Tell(Of("已复制", "Copied"));
                break;
            case PinAction.Save: await SaveAsync(clip, token); break;
        }
    }

    public void Join(Clip[] clips, bool horizontal, int gap) => Run(async token =>
    {
        var result = await Task.Run(() => Combine.Join(clips, horizontal, gap, SKColors.White, token), token);
        Open(new(result));
    });

    private async Task EditAsync(Clip clip, bool ask, CancellationToken token)
    {
        var size = Settings.NoteSize;
        var bitmap = await Task.Run(() => clip.Open(size, token), token);
        Open(new(bitmap), ask);
    }

    private async Task SaveAsync(SaveImage clip, CancellationToken token)
    {
        var path = await Files.QuickSaveAsync(clip, Settings, token);
        token.ThrowIfCancellationRequested();
        Tell(Of("已保存 ", "Saved ") + Path.GetFileName(path));
        if (Settings.ShouldRevealSave) _native.OpenFileLocation(path);
    }

    private async Task<bool> SaveAsAsync(Window window, SaveImage clip, CancellationToken token)
    {
        var format = clip.Preferred(Settings.Format);
        var options = Enum.GetValues<SaveFormat>().Where(clip.Supports).OrderBy(f => f != format).Select(f => new FilePickerFileType(f.ToString().ToUpperInvariant())
        {
            Patterns = f == SaveFormat.Jpeg ? ["*.jpg", "*.jpeg"] : ["*." + Files.Suffix(f)]
        }).ToArray();
        using var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Of("保存截图", "Save screenshot"), DefaultExtension = Files.Suffix(format), ShowOverwritePrompt = true,
            SuggestedFileName = Files.Stem(Settings.FilePattern, clip, DateTimeOffset.Now) + "." + Files.Suffix(format), FileTypeChoices = options
        });
        if (file is null) return false;
        format = Path.GetExtension(file.Name).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => SaveFormat.Jpeg, ".webp" => SaveFormat.Webp, ".png" => SaveFormat.Png,
            _ => throw new UserNotice(Of("文件扩展名应为 .png、.jpg 或 .webp。", "Use .png, .jpg or .webp as the extension."))
        };
        var quality = Settings.Quality;
        // Encode completely before opening a user-selected existing file. A canceled
        // render or codec failure must never truncate the previous contents.
        await using Stream staged = clip.Streams ? CaptureSurface.Temporary() : new MemoryStream();
        await Task.Run(() => clip.Write(staged, format, quality, token), token);
        staged.Position = 0;
        token.ThrowIfCancellationRequested();
        await using var output = await file.OpenWriteAsync();
        if (output.CanSeek) output.SetLength(0);
        await staged.CopyToAsync(output);
        await output.FlushAsync();
        Tell(Of("截图已保存", "Image saved"));
        return true;
    }

    private void Run(Func<CancellationToken, Task> action)
    {
        if (_isStopping || _lifetime.IsCancellationRequested) return;
        _jobs.RemoveAll(t => t.IsCompletedSuccessfully);
        _jobs.Add(ExecuteAsync(action));
    }

    private async Task ExecuteAsync(Func<CancellationToken, Task> action)
    {
        using var framework = AssemblyLoadContext.EnterContextualReflection(null);
        try { await action(_lifetime.Token); }
        catch (OperationCanceledException) when (_isStopping || _lifetime.IsCancellationRequested || _picking?.IsCancellationRequested == true) { }
        catch (UserNotice notice) { Tell(notice.Message, true); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning("Framelet operation failed ({FailureKind}).", ex.GetType().Name);
            var message = ex switch
            {
                UnauthorizedAccessException => Of("无法访问该资源，请检查系统权限。", "Access denied. Check system permissions."),
                InvalidDataException => Of("图片过大、损坏，或格式不受支持。", "The image is too large, damaged or unsupported."),
                IOException => Of("无法读取或写入文件，请检查目录和空间。", "Check the selected folder and available storage."),
                _ => Of("操作未完成。请检查桌面权限，或从帧贴页重试。", "Action unavailable. Check desktop permissions or try again from Framelet.")
            };
            Tell(message, true);
        }
    }

    private void Tell(string text, bool error = false)
    {
        if (_isStopping || _lifetime.IsCancellationRequested || !error && !Settings.HasNotifications) return;
        _feedback?.Close();
        var window = new Feedback(Settings, _windows, text, error, pointer: Pointer());
        _feedback = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_feedback, window)) _feedback = null; };
        window.Show();
    }

    public async ValueTask DisposeAsync()
    {
        if (_isStopping) return;
        _isStopping = true;
        _clientTheme?.Dispose();
        WeakReferenceMessenger.Default.UnregisterAll(this);
        _lifetime.Cancel();
        Settings.PropertyChanged -= OptionsChanged;
        _expire.Stop();
        _expire.Tick -= Expire;
        Changed = null;
        _picker?.Close();
        _feedback?.Close();
        _scroll?.Stop(false);
        foreach (var editor in _editors.ToArray()) editor.Close();
        var release = Keys.DisposeAsync();
        Board.Dispose();
        try { await Task.WhenAll(_jobs.ToArray()); }
        finally { _images?.Dispose(); _images = null; }
        await release;
        await Clipboard.DisposeAsync();
        _x11Clipboard?.Dispose();
        await Recent.DisposeAsync();
        _lifetime.Dispose();
    }
}

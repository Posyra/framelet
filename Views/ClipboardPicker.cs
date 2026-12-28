using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Everywhere.Interop;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Ui.Kit;
using static Posyra.Framelet.Core.Tr;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal enum ClipAction { Paste, Pin, Copy, Attach }
internal sealed record ClipChoice(Clip Item, ClipAction Action);

/// <summary>The picker returns a value after it closes. Pasting never targets the search box.</summary>
internal sealed class ClipboardPicker : Window
{
    public Task<ClipChoice?> Completion => _result.Task;

    private readonly TaskCompletionSource<ClipChoice?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ClipboardBrowser _browser;
    private ClipChoice? _choice;
    private PopupDismissal? _dismissal;
    private readonly IOverlayInputWatcher? _watcher;
    private readonly PickerInput? _input;
    public Task PreviewReady => _browser.PreviewReady;
    public bool IsAttachmentMode { get; }
    public bool UsedDelegatedInput { get; private set; }
    public bool ReturnToEditor { get; private set; }
    public bool HasInput => _input?.IsDelegated == true || IsActive;
    private readonly Kit _kit;
    private readonly Border _surface;
    private readonly WindowMotion _trajectory;
    private readonly FrameletSettings _settings;
    private bool _retiring, _closing;
    internal bool IsResizing => _trajectory.Moving;

    public ClipboardPicker(ClipboardShelf shelf, FrameletSettings settings, ClipAction action, PixelPoint? pointer = null,
        IOverlayInputWatcher? watcher = null, IWindowHelper? inputHelper = null)
        : base(PickerInput.CreateWindow(inputHelper is not null &&
            Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime))
    {
        _watcher = watcher;
        if (inputHelper is not null) _input = new(this, inputHelper, LostInput);
        var kit = _kit = Kit.For(settings);
        _settings = settings;
        _trajectory = new WindowMotion(this, kit.Motion);
        IsAttachmentMode = action == ClipAction.Attach;
        Title = IsAttachmentMode ? Of("帧贴 · 附加到草稿", "Framelet · Attach to draft") : Of("帧贴 · 剪贴板历史", "Framelet · Clipboard history");
        var placement = FloatingPlacement.Choose(Screens, settings.ClipboardPosition, pointer);
        WindowStartupLocation = WindowStartupLocation.Manual;
        MinWidth = 320;
        MinHeight = 244;
        var surface = _surface = kit.Card(new Panel(), 17, 9, kit.Paper).Named("ClipboardChooser");
        PixelPoint? collapsed = null;
        void SizePopup(bool small)
        {
            var work = !IsVisible ? placement : FloatingPlacement.Choose(Screens, FloatingPosition.Display,
                this.PointToScreen(new Point(ClientSize.Width / 2, ClientSize.Height / 2)));
            var requestWidth = small ? settings.ClipboardPopupWidth : Math.Max(520, settings.ClipboardPopupWidth);
            var requestHeight = small ? 121 + settings.ClipboardPopupRows * (settings.IsCompactClipboard ? 31 : 36) : 584;
            var width = Math.Min(requestWidth, Math.Max(MinWidth, work.Work.Width / work.Density - 18));
            var height = Math.Min(requestHeight, Math.Max(MinHeight, work.Work.Height / work.Density - 18));
            if (IsVisible && !small) collapsed ??= Position;
            var origin = !IsVisible ? work.Locate(width, height) : small ? collapsed ?? Position : Position;
            var target = new PixelPoint(Math.Clamp(origin.X, work.Work.X, Math.Max(work.Work.X, work.Work.Right - (int)Math.Ceiling(width * work.Density))),
                Math.Clamp(origin.Y, work.Work.Y, Math.Max(work.Work.Y, work.Work.Bottom - (int)Math.Ceiling(height * work.Density))));
            var before = surface.Padding.Left;
            var after = small ? 9 : 14;
            _trajectory.To(width, height, target, small ? 183 : 213,
                p => surface.Padding = new Thickness(Math.Round(before + (after - before) * p)));
        }
        SizePopup(settings.IsLightweightClipboard);
        WindowDecorations = WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        RequestedThemeVariant = kit.Theme;
        _input?.Prepare();
        _browser = new ClipboardBrowser(kit, shelf, settings, action, SetResult, Cancel, SizePopup);
        surface.Child = _browser;
        Content = surface;
        _browser.Heading.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _trajectory.Complete();
            collapsed = null;
            BeginMoveDrag(e);
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (_retiring) e.Handled = true;
            else if (_input?.IsComposing != true) _browser.HandleKey(this, e);
        }, RoutingStrategies.Tunnel);
        kit.Motion.Enter(surface, y: 3, scale: .98, duration: 155);
        Opened += (_, _) =>
        {
            if (_input is null) _browser.FocusQuery();
            else
            {
                _input.Begin(_browser.FocusQuery);
                UsedDelegatedInput = _input.IsDelegated;
            }
            SetDismissal(settings.ShouldDismissClipboard);
        };
        Closing += (_, _) =>
        {
            _closing = true;
            SetDismissal(false);
            _input?.Dispose();
        };
        Closed += (_, _) =>
        {
            SetDismissal(false);
            _browser.Dispose();
            _input?.Dispose();
            // Background refinement cannot delay delivery. The session drains it separately on unload.
            _result.TrySetResult(_choice);
        };
    }

    public void SetDismissal(bool enabled)
    {
        if (enabled && IsVisible && !_retiring)
        {
            // AppKit reports key loss for a non-activating panel, including IME-owned popups.
            // Do not observe global keys or guess candidate-window bounds while it owns the route.
            var watcher = OperatingSystem.IsMacOS() && _input?.IsDelegated == true ? null : _watcher;
            _dismissal ??= new PopupDismissal(this, () => _browser.HasComposition || _input?.IsComposing == true,
                watcher, DismissOutside, _input?.Capture);
        }
        else { _dismissal?.Dispose(); _dismissal = null; }
    }

    private void LostInput()
    {
        SetDismissal(false);
        if (_settings.ShouldDismissClipboard) DismissOutside();
    }

    public void ShowMode(ClipAction mode)
    {
        if (!IsVisible || _closing || _choice is not null) return;
        if (_retiring)
        {
            _retiring = false;
            ReturnToEditor = false;
            _kit.Motion.Enter(_surface, y: 3, scale: .98, duration: 145);
            SetDismissal(_settings.ShouldDismissClipboard);
        }
        if (_input is { IsDelegated: false })
        {
            _input.Begin(_browser.FocusQuery);
            UsedDelegatedInput |= _input.IsDelegated;
        }
        else if (_input is null) Activate();
        _browser.SetMode(mode);
    }

    private void DismissOutside() => SetResult(null);

    private void Cancel()
    {
        if (!_retiring && !_closing) ReturnToEditor = true;
        SetResult(null);
    }

    private void SetResult(ClipChoice? choice)
    {
        if (_retiring || _closing) return;
        _retiring = true;
        _choice = choice;
        ReturnToEditor |= choice is not null;
        _browser.HideHover();
        SetDismissal(false);
        if (choice?.Action is ClipAction.Paste or ClipAction.Attach)
        {
            // Finish the current routed click/key before retiring the native input peer.
            // Never wait for a fade, a preview decode or a second Enter to start the paste.
            _surface.IsHitTestVisible = false;
            Dispatcher.UIThread.Post(() => { if (!_closing) Close(); }, DispatcherPriority.Input);
            return;
        }
        _kit.Motion.Exit(_surface, () => { if (!_closing && _retiring) Close(); }, scale: .977, y: 3,
            duration: choice is null ? 95 : 73);
    }
}

internal sealed partial class ClipboardBrowser : Border, IDisposable
{
    public Control Heading { get; }
    public bool HasComposition => IsComposing(_query);

    private readonly Kit _k;
    private readonly ClipboardShelf _shelf;
    private readonly FrameletSettings _settings;
    private readonly Action<ClipChoice> _choose;
    private readonly Action _cancel;
    private readonly Action<bool> _resize;
    private readonly Panel _layoutButton = new();
    private readonly TextBlock _title;
    private bool _small;
    private bool _narrow;
    private readonly TextBox _query;
    private readonly StackPanel _filters = Row(2);
    private readonly StackPanel _list = Col(2);
    private readonly ScrollViewer _scroll;
    private readonly Panel _mode = new(), _pause = new(), _clear = new(), _footer = new();
    private TextBlock? _count;
    private readonly List<Button> _rows = [];
    private readonly Dictionary<string, Bitmap> _thumbnails = [];
    private ClipAction _action;
    private ClipKind? _kind;
    private Clip[] _results = [];
    private int _active;
    private int _shown;
    private string _appliedQuery = "";
    private bool _navigated;
    private bool _isConfirming;
    private bool _wasPaused;
    private bool _isDisposed;

    public ClipboardBrowser(Kit kit, ClipboardShelf shelf, FrameletSettings settings, ClipAction action, Action<ClipChoice> choose, Action cancel, Action<bool> resize)
    {
        _k = kit;
        _shelf = shelf;
        _settings = settings;
        _action = action;
        _choose = choose;
        _cancel = cancel;
        _small = settings.IsLightweightClipboard;
        _resize = resize;
        _query = kit.Input(Of("搜索剪贴板…", "Search clipboard…")).Named("SearchHistory");
        _query.MaxLength = 300;
        _query.MinHeight = _query.Height = 32;
        _query.MinWidth = 0;
        _query.Background = Brushes.Transparent;
        _query.BorderThickness = default;
        _query.Padding = new Thickness(4, 5);
        _query.FontSize = 13.5;
        _query.TextChanged += (_, _) => ApplyPendingSearch();
        _list.Margin = new Thickness(0, 0, 4, 0);
        _scroll = Scroll(_list);
        _scroll.ScrollChanged += (_, e) =>
        {
            if (e.OffsetDelta == default) return;
            HideHover();
            if (e.OffsetDelta.Y > 0 && _shown < _results.Length &&
                _scroll.Extent.Height - _scroll.Offset.Y - _scroll.Viewport.Height < 100) AddRows(_shown + 12);
        };
        AddHandler(PointerPressedEvent, (_, _) => HideHover(), RoutingStrategies.Tunnel, handledEventsToo: true);
        _title = kit.Text(Of("剪贴板", "History"), 15, kit.Ink, FontWeight.SemiBold);
        Heading = new Border
        {
            Background = Brushes.Transparent, Padding = new Thickness(2, 1), Child = Row(7, Brand.Mark(23), _title),
            Cursor = new Cursor(StandardCursorType.SizeAll)
        }.Named("HistoryGrip");
        HintTip.Set(Heading, Of("拖动浮窗", "Drag to move"));
        var close = kit.Button(Glyph.X, null, Of("关闭  Esc", "Close  Esc"), cancel, height: 26, iconSize: 15).Named("CloseHistory");
        var input = Columns("Auto,*,Auto,Auto,Auto", 3, Heading, _query, _mode, _layoutButton, close);
        _look = kit.Button(Glyph.Eye, null, Of("预览所选内容  F4", "Preview selection  F4"), ToggleLook, height: 26, iconSize: 16).Named("Look");
        _favorites = kit.Button(Glyph.Star, null, Of("仅显示本机收藏", "Show local favorites only"), ToggleFavorites, height: 26, iconSize: 16).Named("Starred");
        var filters = Columns("*,Auto,Auto,Auto,Auto,Auto", 1, _filters, _favorites, _look, kit.Divider(true), _pause, _clear);
        var results = new Panel { Children = { _scroll, _preview } }.Named("HistoryResults");
        Child = Rows("Auto,Auto,Auto,*,Auto", 5, input, kit.Divider(), filters, results, _footer);
        SizeChanged += (_, args) =>
        {
            if (_narrow == (args.NewSize.Width < 336)) return;
            _narrow = args.NewSize.Width < 336;
            UpdateActions();
        };
        shelf.History.Changed += OnHistoryChanged;
        shelf.StatusChanged += OnStatusChanged;
        UpdateActions();
        Refresh(false);
    }

    public bool FocusQuery() => _query.Focus() || _query.IsKeyboardFocusWithin;

    private void ToggleLayout()
    {
        _small = !_small;
        _resize(_small);
        UpdateActions();
        Refresh(true);
        _k.Motion.Enter(_showLook ? _preview : _scroll, y: 3, duration: 150);
        FocusQuery();
    }

    private void OnStatusChanged()
    {
        if (_wasPaused == _shelf.IsPaused) { UpdateFooter(); return; }
        UpdateActions();
        _k.Motion.Enter(_pause, y: 0, scale: .9, duration: 140);
        _k.Motion.Enter(_footer, y: 2, duration: 115);
    }
    private void OnHistoryChanged()
    {
        // A just-copied item can arrive after the first frame. Follow the head only until
        // the user chooses a position. An in-progress preview must stay on the same item.
        Refresh(_navigated || _showLook || _active > 0);
        // Dropped and expired items must not linger in a popup's thumbnail cache.
        if (_thumbnails.Count == 0) return;
        var live = _shelf.History.Items.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in _thumbnails.Keys.Where(id => !live.Contains(id)).ToArray())
            if (_thumbnails.Remove(id, out var bitmap)) bitmap.Dispose();
    }

    private void UpdateActions()
    {
        if (_isDisposed) return;
        var paste = _action == ClipAction.Paste;
        _title.IsVisible = !_small && !_narrow;
        _layoutButton.Children.Clear();
        var title = _small ? Of("展开详细列表", "Show details") : Of("切换轻量浮窗", "Use small popup");
        _layoutButton.Children.Add(_k.Button(_small ? Glyph.ArrowsDiagonal : Glyph.ArrowsDiagonalMinimize, null,
            title + (OperatingSystem.IsMacOS() ? "  ⌘E" : "  Ctrl+E"), ToggleLayout, height: 26, iconSize: 15).Named("HistoryLayout"));
        _mode.Children.Clear();
        if (_action == ClipAction.Attach)
        {
            var badge = Row(4, _k.Icon(Glyph.Paperclip, 14, _k.Accent),
                _k.Text(Of("附加", "Attach"), 12, _k.Accent, FontWeight.SemiBold)).Named("AttachMode");
            badge.VerticalAlignment = VerticalAlignment.Center;
            HintTip.Set(badge, Of("添加到打开此窗口时的草稿，不会发送", "Add to the original draft without sending"));
            _mode.Children.Add(badge);
        }
        else
        {
            var pasteMode = _k.Button(_narrow ? Glyph.Clipboard : null, _narrow ? null : Of("粘贴", "Paste"),
                Of("选择后粘贴", "Paste the selection"), () => SetMode(ClipAction.Paste), paste ? Tone.Solid : Tone.Plain, 26, 15).Named("PasteMode");
            var pinMode = _k.Button(_narrow ? Glyph.Pin : null, _narrow ? null : Of("贴图", "Pin"),
                Of("贴到桌面", "Pin above the desktop"), () => SetMode(ClipAction.Pin), paste ? Tone.Plain : Tone.Solid, 26, 15).Named("PinMode");
            if (!_narrow) pasteMode.Padding = pinMode.Padding = new Thickness(8, 0);
            _mode.Children.Add(new Border { Child = Row(2, pasteMode, pinMode), Background = _k.Raised,
                Padding = new Thickness(2), CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center });
        }
        _pause.Children.Clear();
        _wasPaused = _shelf.IsPaused;
        _pause.Children.Add(_k.Button(_shelf.IsPaused ? Glyph.PlayerPlay : Glyph.PlayerPause, null,
            _shelf.IsPaused ? Of("继续记录", "Resume collection") : Of("暂停记录", "Pause collection"),
            () => _shelf.SetPaused(!_shelf.IsPaused), _shelf.IsPaused ? Tone.Warning : Tone.Plain, 26, 15).Named("PauseHistory"));
        _clear.Children.Clear();
        _clear.Children.Add(_k.Button(_isConfirming ? Glyph.Check : Glyph.Trash, null,
            _isConfirming ? Of("确认清空普通历史", "Confirm clearing unstarred items") : ClipboardActions.ClearLabel, () =>
            {
                if (_isConfirming) { _isConfirming = false; _shelf.Clear(); }
                else _isConfirming = true;
                UpdateActions();
                _k.Motion.Enter(_footer, y: 3, duration: 124);
                _k.Motion.Enter(_clear, y: 1, scale: .95, duration: 130);
            }, _isConfirming ? Tone.Warning : Tone.Plain, 26, 15).Named("ClearHistory"));
        _filters.Children.Clear();
        foreach (var option in new ClipKind?[] { null, ClipKind.Text, ClipKind.Image, ClipKind.Color })
        {
            var name = KindName(option);
            var icon = option switch { ClipKind.Text => Glyph.LetterT, ClipKind.Image => Glyph.Photo, ClipKind.Color => Glyph.ColorSwatch, _ => Glyph.LayoutList };
            var filter = _k.Button(_narrow ? icon : null, _narrow ? null : name, name, () =>
            {
                if (_kind != option) _k.Motion.Enter(_showLook ? _preview : _scroll, y: 2, duration: 125);
                _kind = option;
                UpdateActions();
                Refresh(false);
                FocusQuery();
            }, _kind == option ? Tone.Accent : Tone.Plain, 26, 15).Named("HistoryFilter." + (option?.ToString() ?? "All"));
            if (!_narrow) filter.Padding = new Thickness(_small ? 6 : 10, 0);
            _filters.Children.Add(filter);
        }
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        _footer.Children.Clear();
        _count = null;
        var warning = _isConfirming ? Of("再按一次清空，保留收藏 · Esc 取消", "Click again to clear · Favorites stay · Esc cancels") :
            _shelf.FavoriteStatus ?? (_shelf.IsPaused ? Of("已暂停记录", "Collection paused") :
            _shelf.HasReadError ? Of("剪贴板忙，正在重试", "Clipboard busy. Retrying…") : null);
        var footer = new Border { Height = 17, Margin = new Thickness(4, 0) };
        if (warning is not null) footer.Child = _k.Text(warning, 11.5, _isConfirming || _shelf.HasFavoriteError ? _k.Danger : _k.Muted).Named("HistoryStatus");
        else
        {
            _count = _k.Text(CountLabel(), 11, _k.Muted, FontWeight.Medium).Named("ClipboardCount");
            var summary = Row(4, _k.Icon(_onlyStars ? Glyph.Star : Glyph.History, 13, _k.Accent), _count);
            HintTip.Set(summary, Of("仅收藏保存到本机，普通记录只存内存", "Only favorites are saved on this device. Other entries stay in memory."));
            var paste = _action == ClipAction.Paste;
            var attach = _action == ClipAction.Attach;
            var primary = attach ? Of("附加到草稿", "Attach to draft") : paste ? Of("粘贴", "Paste") : Of("贴图", "Pin");
            var alternate = paste ? Of("贴图", "Pin") : Of("粘贴", "Paste");
            var shortcuts = Row(12, _k.Text(_showLook ? Of("Esc  返回", "Esc  Back") : Of("F4  预览", "F4  Preview"), 11, _k.Muted),
                _k.Text("⇧↵  " + alternate, 11, _k.Muted), _k.Text("↵  " + primary, 11.5, _k.Accent, FontWeight.SemiBold));
            if (attach) shortcuts.Children[1].IsVisible = false;
            footer.Child = Columns("*,Auto", 4, summary, shortcuts);
        }
        _footer.Children.Add(Col(6, _k.Divider(), footer));
    }

    private static string KindName(ClipKind? kind) => kind switch
    {
        ClipKind.Text => Of("文字", "Text"), ClipKind.Image => Of("图片", "Images"), ClipKind.Color => Of("颜色", "Colors"),
        _ => Of("全部", "All")
    };

    public void SetMode(ClipAction action)
    {
        var changed = _action != action;
        _action = action;
        UpdateActions();
        if (changed)
        {
            _k.Motion.Enter(_mode, y: 0, x: action == ClipAction.Pin ? -4 : 4, duration: 130);
            _k.Motion.Enter(_footer, y: 2, duration: 135);
        }
        Refresh(true);
        FocusQuery();
    }

    private string CountLabel()
    {
        var count = _results.Length;
        if (_onlyStars) return Of($"{count} 条收藏", $"{count} saved");
        var total = Of($"{count} 条", count == 1 ? "1 item" : $"{count} items");
        if (_small) return total;
        var saved = _results.Count(_shelf.History.IsStarred);
        return total + Of($" · 已收藏 {saved} 条", $" · {saved} saved locally");
    }

    private void ApplyPendingSearch()
    {
        if (!_isDisposed && _appliedQuery != (_query.Text ?? "").Trim()) Refresh(false, searchOnly: true);
    }

    private void Refresh(bool preserve, bool searchOnly = false)
    {
        if (_isDisposed) return;
        var query = (_query.Text ?? "").Trim();
        preserve &= query == _appliedQuery;
        if (!preserve) _navigated = false;
        var current = preserve && (uint)_active < (uint)_results.Length ? _results[_active].Id : null;
        // A refinement can only remove matches. Consecutive TextChanged notifications in
        // one dispatch turn use the final text and skip redundant work.
        var source = searchOnly && query.StartsWith(_appliedQuery, StringComparison.OrdinalIgnoreCase)
            ? _results : _shelf.History.Items;
        var next = source.Where(i => (!_onlyStars || _shelf.History.IsStarred(i)) && i.Matches(query, _kind) &&
            (_action != ClipAction.Pin || _settings.CanPinText || i.Kind == ClipKind.Image)).ToArray();
        _appliedQuery = query;
        var index = current is null ? -1 : Array.FindIndex(next, c => c.Id == current);
        var active = index >= 0 ? index : preserve ? Math.Clamp(_active, 0, Math.Max(0, next.Length - 1)) : 0;
        var retained = 0;
        if (searchOnly)
        {
            // Row callbacks and shortcuts are index-based. Reuse just the unchanged prefix,
            // retaining the thumbnail, pointer target and automation identity of each row.
            while (retained < _shown && retained < next.Length && ReferenceEquals(next[retained], _results[retained])) retained++;
        }
        if (retained == 0) ReleaseRows();
        else
        {
            if (_active != active && _active < retained) _k.SetTone(_rows[_active], Tone.Plain);
            if (_active != active && active < retained) _k.SetTone(_rows[active], Tone.Accent);
            _rows.RemoveRange(retained, _rows.Count - retained);
            _list.Children.RemoveRange(retained, _list.Children.Count - retained);
        }
        _results = next;
        _clear.IsEnabled = !_onlyStars && _shelf.History.Items.Count > _shelf.History.StarCount;
        if (!_clear.IsEnabled && _isConfirming) { _isConfirming = false; UpdateActions(); }
        if (_count is not null) _count.Text = CountLabel();
        _active = active;
        _shown = retained;
        var wasLooking = _showLook;
        UpdateLook();
        if (wasLooking != _showLook) UpdateFooter();
        if (_results.Length == 0)
        {
            var message = _onlyStars && _shelf.History.StarCount == 0 ? Of("点上方星标返回列表，按 Ctrl / ⌘ + S 收藏到本机。", "Turn off the star filter, then press Ctrl / ⌘ + S to save an item on this device.") :
                _onlyStars ? Of("没有匹配的收藏", "No matching favorites") :
                _shelf.History.Items.Count > 0 ? Of("没有匹配项", "No matching entries") :
                _shelf.IsEnabled ? Of("复制文字、图片或色值后，可在这里找回", "Copy text, an image or a color to see it here") :
                Of("请在模组设置中开启剪贴板历史", "Enable clipboard history in mod settings");
            _list.Children.Add(Col(12, _k.Icon(Glyph.ClipboardList, 36, _k.Accent).Center(), _k.Text(message, 13, _k.Muted, wrap: true).Center()).Margin(15, _small ? 22 : 60));
            return;
        }
        // Paint the visible area and all nine number shortcuts first. Extend on scroll or navigation.
        var page = _small ? Math.Max(9, _settings.ClipboardPopupRows + 2) : 13;
        AddRows(Math.Max(page, _active + 5));
        if (!preserve || _active == 0) _scroll.Offset = default;
        else _rows[_active].BringIntoView();
    }

    private void AddRows(int end)
    {
        if (_list.Children.Count > _shown) _list.Children.RemoveAt(_shown);
        for (; _shown < Math.Min(end, _results.Length); _shown++)
        {
            var entry = _results[_shown];
            _list.Children.Add(_small ? QuickRow(entry, _shown) : DetailedRow(entry, _shown));
        }
        if (_shown < _results.Length)
            _list.Children.Add(_k.Button(Glyph.ChevronDown, Of("显示更多", "Show more"), Of("显示更多", "Show more"), () => AddRows(_shown + 18), Tone.Soft));
    }

    public void HandleKey(object? sender, KeyEventArgs e)
    {
        HideHover();
        if (e.Handled || _isDisposed || IsComposing(_query)) return;
        var primary = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        var idx = (int)e.Key - (int)Key.D1;
        // Avalonia queues TextChanged. Never act on a row from the previous query when
        // typing and confirming inside the same dispatcher turn (including IME commits).
        if (primary || e.Key is Key.Enter or Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.F4 or Key.Delete or Key.Space)
            ApplyPendingSearch();
        if (e.Key == Key.Escape)
        {
            if (_isConfirming) { _isConfirming = false; UpdateActions(); }
            else if (_showLook) ToggleLook();
            else if (!string.IsNullOrEmpty(_query.Text)) _query.Text = "";
            else _cancel();
        }
        else if (primary && e.Key == Key.E) ToggleLayout();
        else if (primary && e.Key == Key.F) { FocusQuery(); _query.SelectAll(); }
        else if (primary && idx is >= 0 and < 9 && idx < _results.Length) Pick(_results[idx], _action);
        else if (_results.Length == 0) return;
        else if (e.Key == Key.F4 || e.Key == Key.Space && string.IsNullOrEmpty(_query.Text) && e.KeyModifiers == KeyModifiers.None) ToggleLook();
        else if (primary && e.Key == Key.S) Star(_results[_active]);
        else if (e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown)
        {
            var step = _small ? _settings.ClipboardPopupRows - 1 : 7;
            Move(e.Key switch { Key.Up => -1, Key.Down => 1, Key.PageUp => -step, _ => step });
        }
        else if (e.Key == Key.Enter)
        {
            var action = _action != ClipAction.Attach && e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? (_action == ClipAction.Paste ? ClipAction.Pin : ClipAction.Paste) : _action;
            Pick(_results[_active], action);
        }
        else if (primary && e.Key == Key.C && string.IsNullOrEmpty(_query.SelectedText)) Pick(_results[_active], ClipAction.Copy);
        else if (e.Key == Key.Delete && (primary || string.IsNullOrEmpty(_query.Text))) _shelf.Forget(_results[_active]);
        else return;
        e.Handled = true;
    }

    private void Pick(Clip item, ClipAction action)
    {
        if (_isDisposed || action == ClipAction.Pin && !_settings.CanPinText && item.Kind != ClipKind.Image) return;
        ApplyPendingSearch();
        if (!_results.Any(result => result.Id == item.Id)) return;
        _choose(new(item, action));
    }

    private void ReleaseRows()
    {
        HideHover();
        _list.Children.Clear();
        _rows.Clear();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _shelf.History.Changed -= OnHistoryChanged;
        _shelf.StatusChanged -= OnStatusChanged;
        ReleaseLook();
        ReleaseRows();
        foreach (var bitmap in _thumbnails.Values) bitmap.Dispose();
        _thumbnails.Clear();
        _results = [];
    }
}

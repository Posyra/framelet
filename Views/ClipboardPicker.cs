using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Ui.Kit;
using static Posyra.Framelet.Core.Tr;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal enum ClipAction { Paste, Pin, Copy }
internal sealed record ClipChoice(Clip Item, ClipAction Action);

/// <summary>The picker returns a value after it closes. Pasting never targets the search box.</summary>
internal sealed class ClipboardPicker : Window
{
    public Task<ClipChoice?> Completion => _result.Task;

    private readonly TaskCompletionSource<ClipChoice?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ClipboardBrowser _browser;
    private ClipChoice? _choice;
    private PopupDismissal? _dismissal;
    private readonly Func<uint>? _presses;
    private readonly Func<PixelPoint?>? _pointer;

    public ClipboardPicker(ClipboardShelf shelf, FrameletSettings settings, ClipAction action, PixelPoint? pointer = null,
        Func<uint>? presses = null, Func<PixelPoint?>? currentPointer = null)
    {
        _presses = presses;
        _pointer = currentPointer;
        var kit = Kit.For(settings);
        Title = Of("帧贴 · 剪贴板历史", "Framelet · Clipboard history");
        Width = 530;
        Height = 600;
        MinWidth = 390;
        MinHeight = 315;
        var placement = FloatingPlacement.Choose(Screens, settings.ClipboardPosition, pointer);
        Width = Math.Min(Width, Math.Max(MinWidth, placement.Work.Width / placement.Density - 30));
        Height = Math.Min(Height, Math.Max(MinHeight, placement.Work.Height / placement.Density - 40));
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = placement.Locate(Width, Height);
        WindowDecorations = WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        RequestedThemeVariant = kit.Theme;
        _browser = new ClipboardBrowser(kit, shelf, settings, action, SetResult, Close);
        Content = kit.Card(_browser, 18, 15).Named("ClipboardChooser");
        _browser.Heading.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        AddHandler(KeyDownEvent, _browser.HandleKey, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            _browser.FocusQuery();
            SetDismissal(settings.ShouldDismissClipboard);
        };
        Closed += (_, _) =>
        {
            SetDismissal(false);
            _browser.Dispose();
            _ = CompleteAsync();
        };
    }

    public void SetDismissal(bool enabled)
    {
        if (enabled && IsVisible) _dismissal ??= new PopupDismissal(this, () => _browser.HasComposition, _presses, _pointer);
        else { _dismissal?.Dispose(); _dismissal = null; }
    }

    private async Task CompleteAsync()
    {
        // Do not leave a decoder retaining the collectible assembly during hot unload.
        try { await _browser.PreviewReady; }
        finally { _result.TrySetResult(_choice); }
    }

    public void ShowMode(ClipAction mode)
    {
        if (!IsVisible) return;
        Activate();
        _browser.SetMode(mode);
    }

    private void SetResult(ClipChoice choice)
    {
        _choice = choice;
        Close();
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
    private readonly TextBox _query;
    private readonly StackPanel _filters = Row(3);
    private readonly StackPanel _list = Col(3);
    private readonly ScrollViewer _scroll;
    private readonly Panel _mode = new(), _pause = new(), _clear = new(), _footer = new();
    private readonly TextBlock _count;
    private readonly List<Button> _rows = [];
    private readonly List<Bitmap> _thumbnails = [];
    private ClipAction _action;
    private ClipKind? _kind;
    private Clip[] _results = [];
    private int _active;
    private int _shown;
    private bool _isConfirming;
    private bool _isDisposed;

    public ClipboardBrowser(Kit kit, ClipboardShelf shelf, FrameletSettings settings, ClipAction action, Action<ClipChoice> choose, Action cancel)
    {
        _k = kit;
        _shelf = shelf;
        _settings = settings;
        _action = action;
        _choose = choose;
        _cancel = cancel;
        _query = kit.Input(Of("搜索文字、颜色或图片尺寸", "Search text, colors or dimensions")).Named("SearchHistory");
        _query.MaxLength = 300;
        _query.TextChanged += (_, _) => Refresh(false);
        _count = kit.Text("", 12, kit.Muted, FontWeight.Medium);
        _scroll = Scroll(_list);
        Heading = Row(9, Brand.Mark(29), kit.Text(Of("剪贴板历史", "Clipboard history"), 17, kit.Ink, FontWeight.SemiBold), _count);
        var title = Columns("*,Auto,Auto,Auto", 3, Heading, _pause, _clear,
            kit.Button(Glyph.X, null, Of("关闭  Esc", "Close  Esc"), cancel, height: 30).Named("CloseHistory"));
        var input = Columns("*,Auto", 8, _query, _mode);
        _look = kit.Button(Glyph.Eye, null, Of("预览所选内容  F4", "Preview selection  F4"), ToggleLook, height: 28).Named("Look");
        _favorites = kit.Button(Glyph.Star, null, Of("仅显示收藏", "Show favorites only"), ToggleFavorites, height: 28).Named("Starred");
        var filters = Columns("*,Auto,Auto", 3, _filters, _favorites, _look);
        var results = new Panel { Children = { _scroll, _preview } };
        Child = Rows("Auto,Auto,Auto,*,Auto", 10, title, input, filters, results, _footer);
        shelf.History.Changed += OnHistoryChanged;
        shelf.StatusChanged += OnStatusChanged;
        UpdateActions();
        Refresh(false);
    }

    public void FocusQuery() => _query.Focus();

    private void OnStatusChanged() { UpdateActions(); Refresh(true); }
    private void OnHistoryChanged() => Refresh(true);

    private void UpdateActions()
    {
        if (_isDisposed) return;
        var paste = _action == ClipAction.Paste;
        _mode.Children.Clear();
        _mode.Children.Add(Row(3,
            _k.Button(null, Of("粘贴", "Paste"), Of("选择后粘贴", "Paste the selection"), () => SetMode(ClipAction.Paste), paste ? Tone.Accent : Tone.Soft, 36).Named("PasteMode"),
            _k.Button(null, Of("贴图", "Pin"), Of("贴到桌面", "Pin above the desktop"), () => SetMode(ClipAction.Pin), paste ? Tone.Soft : Tone.Accent, 36).Named("PinMode")));
        _pause.Children.Clear();
        _pause.Children.Add(_k.Button(_shelf.IsPaused ? Glyph.PlayerPlay : Glyph.PlayerPause, null,
            _shelf.IsPaused ? Of("继续记录", "Resume collection") : Of("暂停记录", "Pause collection"),
            () => _shelf.SetPaused(!_shelf.IsPaused), _shelf.IsPaused ? Tone.Warning : Tone.Plain, 30).Named("PauseHistory"));
        _clear.Children.Clear();
        _clear.Children.Add(_k.Button(_isConfirming ? Glyph.Check : Glyph.Trash, null,
            _isConfirming ? Of("确认清空", "Confirm clear") : Of("清空历史", "Clear history"), () =>
            {
                if (_isConfirming) _shelf.Clear();
                _isConfirming = !_isConfirming;
                UpdateActions();
            }, _isConfirming ? Tone.Warning : Tone.Plain, 30).Named("ClearHistory"));
        _filters.Children.Clear();
        foreach (var option in new ClipKind?[] { null, ClipKind.Text, ClipKind.Image, ClipKind.Color })
        {
            var name = KindName(option);
            _filters.Children.Add(_k.Button(null, name, name, () =>
            {
                _kind = option;
                UpdateActions();
                Refresh(false);
                FocusQuery();
            }, _kind == option ? Tone.Accent : Tone.Plain, 28).Named("HistoryFilter." + (option?.ToString() ?? "All")));
        }
        _footer.Children.Clear();
        var hint = _isConfirming ? Of("再次点击对勾清空历史 · Esc 取消", "Click the check mark to clear · Esc cancels") :
            _shelf.IsPaused ? Of("已暂停 · 新复制的内容不会进入历史", "Paused · New copies are not collected") :
            _shelf.HasReadError ? Of("剪贴板忙，正在重试", "Clipboard busy. Retrying…") :
            Of("↑ ↓ 选择    F4 预览    ↵ 确认    ⇧↵ 切换动作", "↑ ↓ Move    F4 Preview    ↵ Use    ⇧↵ Switch");
        _footer.Children.Add(Col(10, _k.Divider(), Columns("*,Auto", 8, _k.Text(hint, 11.5, _isConfirming ? _k.Danger : _k.Muted),
            _k.Text(Of("仅内存", "Memory only"), 11.5, _k.Accent, FontWeight.SemiBold))));
    }

    private static string KindName(ClipKind? kind) => kind switch
    {
        ClipKind.Text => Of("文字", "Text"), ClipKind.Image => Of("图片", "Images"), ClipKind.Color => Of("颜色", "Colors"),
        _ => Of("全部", "All")
    };

    public void SetMode(ClipAction action)
    {
        _action = action;
        UpdateActions();
        Refresh(true);
        FocusQuery();
    }

    private void Refresh(bool preserve)
    {
        if (_isDisposed) return;
        var current = preserve && (uint)_active < (uint)_results.Length ? _results[_active].Id : null;
        ReleaseRows();
        _results = _shelf.History.Items.Where(i => (!_onlyStars || _shelf.History.IsStarred(i)) && i.Matches(_query.Text ?? "", _kind) &&
            (_action != ClipAction.Pin || _settings.CanPinText || i.Kind == ClipKind.Image)).ToArray();
        _count.Text = _results.Length.ToString();
        var index = current is null ? -1 : Array.FindIndex(_results, c => c.Id == current);
        _active = index >= 0 ? index : preserve ? Math.Clamp(_active, 0, Math.Max(0, _results.Length - 1)) : 0;
        _shown = 0;
        UpdateLook();
        if (_results.Length == 0)
        {
            var message = _onlyStars ? Of("没有匹配的收藏。按 Ctrl / ⌘ + S 收藏一条记录。", "No matching favorites. Press Ctrl / ⌘ + S to star an item.") :
                _shelf.History.Items.Count > 0 ? Of("没有匹配项", "No matching entries") :
                _shelf.IsEnabled ? Of("复制文字、图片或色值后，可在这里找回", "Copy text, an image or a color to see it here") :
                Of("请在模组设置中开启剪贴板历史", "Enable clipboard history in mod settings");
            _list.Children.Add(Col(12, _k.Icon(Glyph.ClipboardList, 36, _k.Accent).Center(), _k.Text(message, 13, _k.Muted, wrap: true).Center()).Margin(15, 60));
            return;
        }
        AddRows(Math.Max(18, _active + 5));
        if (!preserve || _active == 0) _scroll.Offset = default;
        else _rows[_active].BringIntoView();
    }

    private void AddRows(int end)
    {
        if (_list.Children.Count > _shown) _list.Children.RemoveAt(_shown);
        for (; _shown < Math.Min(end, _results.Length); _shown++)
        {
            var entry = _results[_shown];
            var isCompact = _settings.IsCompactClipboard;
            var icon = Thumbnail(entry, isCompact ? 30 : 42);
            var title = entry.Text is null ? Of("图片", "Image") + "   " + entry.Dimensions : entry.Preview;
            var description = entry.Kind switch
            {
                ClipKind.Image => "PNG",
                ClipKind.Color => Pixels.Rgb(entry.Color),
                _ => Of($"{entry.Text?.Length} 字符", $"{entry.Text?.Length} characters")
            };
            var line = _k.Text(title, 13.5, _k.Ink, FontWeight.Medium);
            var body = isCompact ? Col(0, line) : Col(4, line, _k.Text($"{description}   ·   {entry.Time.LocalDateTime:t}", 11.5, _k.Muted));
            var number = _shown < 9 ? _k.Keycap((OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+") + (_shown + 1)) : new Border();
            var select = _k.Surface(Columns("Auto,*,Auto", 11, icon, body, number), title, () => Pick(entry, _action), _shown == _active ? Tone.Accent : Tone.Plain)
                .Named("HistoryRow." + _shown);
            select.Padding = new Thickness(8, 6);
            _rows.Add(select);
            var copy = _k.Button(Glyph.Copy, null, Of("仅复制", "Copy only"), () => Pick(entry, ClipAction.Copy), height: 28, iconSize: 15);
            var remove = _k.Button(Glyph.X, null, Of("移除这条记录", "Remove this entry"), () => _shelf.History.Forget(entry.Id), height: 28, iconSize: 15);
            var star = StarButton(entry).Named("Star." + _shown);
            _list.Children.Add(Columns("*,Auto,Auto,Auto", 0, select, star, copy, remove));
        }
        if (_shown < _results.Length)
            _list.Children.Add(_k.Button(Glyph.ChevronDown, Of("显示更多", "Show more"), Of("显示更多", "Show more"), () => AddRows(_shown + 18), Tone.Soft));
    }

    private Border Thumbnail(Clip entry, int size)
    {
        var thumbnail = new Border
        {
            Width = size + 8, Height = size, Background = _k.Raised, CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1), BorderBrush = _k.Line, ClipToBounds = true
        };
        if (entry.Kind == ClipKind.Color) thumbnail.Background = Brush(entry.Color);
        else if (entry.Thumbnail is { } bytes)
        {
            using var stream = new MemoryStream(bytes, false);
            var bitmap = Bitmap.DecodeToWidth(stream, 108);
            _thumbnails.Add(bitmap);
            thumbnail.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
        else thumbnail.Child = _k.Icon(Glyph.AlignLeft, 18, _k.Muted);
        return thumbnail;
    }

    public void HandleKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _isDisposed || IsComposing(_query)) return;
        var primary = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        var idx = (int)e.Key - (int)Key.D1;
        if (e.Key == Key.Escape)
        {
            if (_isConfirming) { _isConfirming = false; UpdateActions(); }
            else if (_showLook) ToggleLook();
            else if (!string.IsNullOrEmpty(_query.Text)) _query.Text = "";
            else _cancel();
        }
        else if (primary && e.Key == Key.F) { FocusQuery(); _query.SelectAll(); }
        else if (primary && idx is >= 0 and < 9 && idx < _results.Length) Pick(_results[idx], _action);
        else if (_results.Length == 0) return;
        else if (e.Key == Key.F4 || e.Key == Key.Space && string.IsNullOrEmpty(_query.Text) && e.KeyModifiers == KeyModifiers.None) ToggleLook();
        else if (primary && e.Key == Key.S) Star(_results[_active]);
        else if (e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown)
        {
            Move(e.Key switch { Key.Up => -1, Key.Down => 1, Key.PageUp => -6, _ => 6 });
        }
        else if (e.Key == Key.Enter)
        {
            var action = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? (_action == ClipAction.Paste ? ClipAction.Pin : ClipAction.Paste) : _action;
            Pick(_results[_active], action);
        }
        else if (primary && e.Key == Key.C && string.IsNullOrEmpty(_query.SelectedText)) Pick(_results[_active], ClipAction.Copy);
        else if (e.Key == Key.Delete && (primary || string.IsNullOrEmpty(_query.Text))) _shelf.History.Forget(_results[_active].Id);
        else return;
        e.Handled = true;
    }

    private void Pick(Clip item, ClipAction action)
    {
        if (action == ClipAction.Pin && !_settings.CanPinText && item.Kind != ClipKind.Image) return;
        _choose(new(item, action));
    }

    private void ReleaseRows()
    {
        _list.Children.Clear();
        _rows.Clear();
        foreach (var bitmap in _thumbnails) bitmap.Dispose();
        _thumbnails.Clear();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _shelf.History.Changed -= OnHistoryChanged;
        _shelf.StatusChanged -= OnStatusChanged;
        ReleaseLook();
        ReleaseRows();
        _results = [];
    }
}

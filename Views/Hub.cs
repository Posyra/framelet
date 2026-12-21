using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Everywhere.I18N;
using Everywhere.Views;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;
using LocaleKey = Posyra.Framelet.I18N.LocaleKey;

namespace Posyra.Framelet.Views;

/// <summary>Dedicated navigation route. The host owns page selection, layout and back history.</summary>
internal sealed class Hub : Border, IMainViewNavigationTopLevelItem, IDisposable
{
    public int Index => 46;
    public Glyph Icon => Glyph.Screenshot;
    public IDynamicLocaleKey TitleKey { get; } = new DynamicLocaleKey(LocaleKey.Framelet_Title);
    public string RouteKey { get; }

    private readonly FrameletSession _session;
    private readonly Action _settings;
    private readonly StackPanel _root = Col(16);
    private readonly ScrollViewer _scroll;
    private readonly Panel _body = new();
    private HashSet<string> _tileKeys = [];
    private HashSet<string> _previousKeys = [];
    private bool _joining;
    private readonly WrapPanel _tabs = new();
    private readonly Dictionary<string, Bitmap> _previews = [];
    private readonly HashSet<string> _visibleImages = [];
    private readonly Dictionary<Section, Button> _tabButtons = [];
    private readonly Border _tabStrip = new();
    private string? _commandKey;
    private int _pinCount = -1;
    private readonly List<string> _selected = [];
    private readonly Grid _navigation;
    private readonly Border _appearance = new();
    private readonly Border _commands = new();
    private Kit _k;
    private Section _section;
    private int _visibleCount = 12;
    private int _visibleClips = 12;
    private bool _onlyFavorites;
    private bool _isAttached, _isDisposed, _isQueued, _confirmClear, _confirmPins;
    private bool _isStacked;
    private int _columns;
    private int _gap = 8;

    public Hub(string route, FrameletSession session, Action openSettings)
    {
        Name = "FrameletHub";
        RouteKey = route;
        _session = session;
        _settings = openSettings;
        _navigation = Columns("*,Auto", 8, _tabStrip, _appearance);
        _k = Kit.For(session.Settings);
        _scroll = Scroll(_root);
        Child = _scroll;
        _root.Margin = new Thickness(23, 22, 23, 26);
        _root.MaxWidth = 1450;
        AttachedToVisualTree += Attached;
        DetachedFromVisualTree += Detached;
        ActualThemeVariantChanged += UpdateTheme;
        SizeChanged += Resize;
        session.Changed += Queue;
        session.Recent.History.Changed += Queue;
        session.Clipboard.History.Changed += ClipboardChanged;
        session.Clipboard.StatusChanged += ClipboardChanged;
    }

    private void Attached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        if (_isDisposed) return;
        _isAttached = true;
        _session.SetMain(TopLevel.GetTopLevel(this) as Window);
        Rebuild();
    }

    private void Detached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        _isAttached = false;
        _confirmClear = _confirmPins = false;
        _selected.Clear();
        _k.Motion.ClearOutgoing(_body);
        _body.Children.Clear();
        _tileKeys.Clear();
        _previousKeys.Clear();
        ReleaseImages();
    }

    private void UpdateTheme(object? sender, EventArgs args) => Rebuild();
    private void ClipboardChanged() { if (_section == Section.Clipboard) Queue(); }

    public void Rebuild()
    {
        if (!_isAttached || _isDisposed) return;
        _k.Motion.ClearOutgoing(_body);
        _k = Kit.For(_session.Settings);
        Background = Wash(_k.Ground, _k.Paper);
        _root.Children.Clear();
        _tabButtons.Clear();
        _commandKey = null;
        var options = _k.Button(Glyph.Adjustments, null, Of("模组选项", "Mod preferences"), _settings, Tone.Soft, 36, 19).Named("Settings");
        var open = _k.Button(Glyph.FolderOpen, Of("打开图片", "Open image"), Of("从文件导入并编辑", "Annotate an image file"), () =>
        {
            if (TopLevel.GetTopLevel(this) is Window owner) _session.OpenFile(owner);
        }, Tone.Soft, 36).Named("Import");
        var brand = _k.Text(Of("Framelet  ·  Everywhere", "Everywhere  ·  Workspace"), 11.5, _k.Muted, FontWeight.Medium);
        var title = Columns("Auto,*", 12, Brand.Mark(43), Col(3, _k.Text(Title, 23.5, _k.Ink, FontWeight.SemiBold), brand));
        open.CornerRadius = options.CornerRadius = new CornerRadius(11);
        open.BorderThickness = options.BorderThickness = new Thickness(1);
        open.BorderBrush = options.BorderBrush = _k.Line;
        var heading = Columns("*,Auto,Auto", 8, title, open, options);
        _tabStrip.CornerRadius = new CornerRadius(13);
        _tabStrip.Background = _k.Paper;
        _tabStrip.BorderThickness = new Thickness(1);
        _tabStrip.BorderBrush = _k.Line;
        _tabStrip.Child = _tabs;
        _tabStrip.HorizontalAlignment = HorizontalAlignment.Left;
        _tabStrip.Padding = new Thickness(3);
        _appearance.Child = Appearance();
        _root.Children.AddRange([heading, _commands, _navigation, _body]);
        Refresh();
        _k.Motion.Enter(heading, y: -4, duration: 215);
        _k.Motion.Enter(_commands, y: 8, delay: 20, duration: 275);
        _k.Motion.Enter(_navigation, y: 7, delay: 48, duration: 275);
        _k.Motion.Enter(_body, y: 9, delay: 70, duration: 290);
    }

    private void Queue()
    {
        if (_isDisposed || !_isAttached || _isQueued) return;
        _isQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _isQueued = false;
            if (_isDisposed || !_isAttached) return;
            if (!_k.Matches(_session.Settings)) Rebuild(); else Refresh();
        }, DispatcherPriority.Background);
    }

    private void Resize(object? sender, SizeChangedEventArgs args)
    {
        if (_isDisposed || !_isAttached || !args.WidthChanged) return;
        _k.Motion.Present(_appearance, Bounds.Width >= 682, y: 2, scale: .98);
        if (_isStacked != (Bounds.Width < 790) || _columns != ColumnCount) Queue();
    }

    private int ColumnCount => Math.Clamp((int)((Bounds.Width - 35) / 268), 1, 4);

    private Control Appearance()
    {
        var options = _session.Settings;
        var row = Row(3);
        foreach (var value in Enum.GetValues<PaletteChoice>().OrderByDescending(p => p == PaletteChoice.Everywhere))
        {
            var name = value switch
            {
                PaletteChoice.Everywhere => Of("跟随 Everywhere 配色", "Everywhere colors"),
                PaletteChoice.Sky => Of("晴空蓝", "Morning sky"),
                PaletteChoice.Iris => Of("鸢尾紫", "Soft iris"),
                PaletteChoice.Peach => Of("蜜桃粉", "Peach blossom"),
                _ => Of("薄荷青", "Fresh mint")
            };
            var dot = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = _k.Sample(value) }.Center();
            if (options.Palette == value) dot.Child = _k.Icon(Glyph.Check, 12, _k.OnSolid);
            var button = _k.Surface(dot, name, () => options.Palette = value).Named("Palette." + value);
            button.BorderBrush = options.Palette == value ? _k.Accent : Brushes.Transparent;
            button.BorderThickness = new Thickness(1.25);
            button.Width = button.Height = 25;
            button.CornerRadius = new CornerRadius(13);
            HintTip.Set(button, name);
            row.Children.Add(button);
        }
        var (icon, tip) = options.Theme switch
        {
            ThemeChoice.Dark => (Glyph.Moon, Of("深色 · 切换为跟随 Everywhere", "Dark · Follow Everywhere")),
            ThemeChoice.Light => (Glyph.Sun, Of("浅色 · 切换为深色", "Light · Use dark theme")),
            _ => (Glyph.SunMoon, Of("跟随宿主 · 切换为浅色", "Follow Everywhere · Use light theme"))
        };
        row.Children.Add(_k.Divider(true));
        row.Children.Add(_k.Button(icon, null, tip, () => options.Theme = options.Theme switch
        {
            ThemeChoice.Light => ThemeChoice.Dark, ThemeChoice.Dark => ThemeChoice.System, _ => ThemeChoice.Light
        }, height: 30, iconSize: 16).Named("CycleTheme"));
        return row.Center();
    }

    private void Refresh(int direction = 0)
    {
        _k.Motion.Present(_appearance, Bounds.Width >= 682, y: 2, scale: .98);
        var stack = Bounds.Width < 790;
        var rebuildTabs = _isStacked != stack || _tabButtons.Count == 0 || _pinCount != _session.Board.Pins.Count;
        _isStacked = stack;
        _columns = ColumnCount;
        var commandKey = $"{stack}/{_session.CanRepeat}/{_session.Recent.HasStorageError}/" +
            string.Join('|', _session.Keys.Bindings.Values.Select(b => $"{b.Command}/{b.Label}/{b.State}"));
        if (_commandKey != commandKey)
        {
            _commandKey = commandKey;
            _commands.Child = Commands();
        }
        if (rebuildTabs)
        {
            _pinCount = _session.Board.Pins.Count;
            _tabs.Children.Clear();
            _tabButtons.Clear();
            foreach (var section in Enum.GetValues<Section>())
            {
                var (icon, name) = section switch
                {
                    Section.Recent => (Glyph.History, Of("最近截图", "Recents")),
                    Section.Pins => (Glyph.Pinned, Of("贴图", "Pins") + $"  {_pinCount}"),
                    Section.Clipboard => (Glyph.ClipboardList, Of("剪贴板", "Clipboard")),
                    _ => (Glyph.Keyboard, Of("快捷键", "Shortcuts"))
                };
                var tab = _k.Button(icon, name, name, () => Switch(section), section == _section ? Tone.Accent : Tone.Plain, 33, 16).Named("Page." + section);
                tab.CornerRadius = new CornerRadius(10);
                tab.Padding = new Thickness(stack ? 8 : 13, 0);
                tab.Margin = new Thickness(1, 0);
                _tabs.Children.Add(tab);
                _tabButtons.Add(section, tab);
            }
        }
        foreach (var (key, button) in _tabButtons) _k.SetTone(button, key == _section ? Tone.Accent : Tone.Plain);
        _k.Motion.ClearOutgoing(_body);
        var previous = _body.Children.LastOrDefault();
        if (direction == 0) _body.Children.Clear();
        (_previousKeys, _tileKeys) = (_tileKeys, _previousKeys);
        _tileKeys.Clear();
        _visibleImages.Clear();
        var current = _section switch
        {
            Section.Pins => Pins(), Section.Clipboard => ClipboardPage(), Section.Keys => Keys(), _ => Recents()
        };
        _body.Children.Add(current);
        var removed = new List<Bitmap>();
        foreach (var id in _previews.Keys.Where(id => !_visibleImages.Contains(id)).ToArray())
            if (_previews.Remove(id, out var released)) removed.Add(released);
        void Release() { foreach (var bitmap in removed) bitmap.Dispose(); }
        if (direction != 0 && previous is not null)
        {
            // Retain only the previous tab's visible thumbnails through its last paint.
            // A delete, expiry or clear operation always removes its contents synchronously.
            _k.Motion.Retire(_body, previous, Release);
            _k.Motion.Enter(current, y: 0, x: direction * 13, duration: 202);
        }
        else Release();
    }

    private void Switch(Section section)
    {
        if (section == _section) return;
        var direction = section > _section ? 1 : -1;
        _section = section;
        _confirmPins = _confirmClear = false;
        _onlyFavorites = false;
        _visibleClips = 12;
        _selected.Clear();
        _joining = false;
        Refresh(direction);
    }

    private Control Commands()
    {
        var grab = Launch(Command.Capture, _k.Main, Of("截图标注", "Capture"), Of("框选、标注和保存", "Select and annotate"));
        var ask = Launch(Command.Ask, _k.Iris, Of("截图提问", "Ask Everywhere"), Of("读图、提取文字和翻译", "Explain or translate"));
        var pin = Launch(Command.Pin, _k.Sky, Of("快捷贴图", "Pin clipboard"), Of("贴出最新图片、文字或颜色", "Image, text or color"));
        var cards = _isStacked ? Rows("Auto,Auto,Auto", 7, grab, ask, pin) : Columns("*,*,*", 12, grab, ask, pin);
        var row = new WrapPanel();
        void Mode(string key, Glyph? icon, string label, Action action, bool enabled = true, Control? symbol = null)
        {
            var button = _k.Button(icon, label, label, action, Tone.Plain, 33, 16, symbol).Named("Quick." + key);
            button.IsEnabled = enabled;
            button.Padding = new Thickness(9, 0);
            button.Margin = new Thickness(1, 1);
            row.Children.Add(button);
        }
        Mode("Screen", Glyph.DeviceDesktop, Of("整屏", "Display"), () => _session.Capture(CaptureMode.Screen, true));
        Mode("Window", Glyph.Window, Of("窗口", "Window"), () => _session.Capture(CaptureMode.Window, true));
        Mode("Element", Glyph.Scan, Of("控件", "Element"), () => _session.Capture(CaptureMode.Element, true));
        Mode("Region", Glyph.SquareDashed, Of("宿主选区", "Picker"), () => _session.Capture(CaptureMode.Native, true));
        Mode("Scroll", null, Of("长截图", "Scroll"), () => _session.Execute(Command.Scroll, true), symbol: _k.ScrollGlyph(18));
        Mode("Countdown", Glyph.Clock, Of("延时 3 秒", "3 s timer"), () => _session.Capture(_session.Settings.Capture, true, delay: 3));
        Mode("Repeat", Glyph.Refresh, Of("重截上次区域", "Repeat area"), () => _session.Execute(Command.Repeat, true), _session.CanRepeat);
        Mode("Annotate", Glyph.PhotoEdit, Of("编辑剪贴板", "Edit clipboard"), _session.EditClipboard);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        var content = Col(11, cards, _k.Card(row, 14, 5));
        if (_session.Keys.Bindings.Values.Any(k => k.HasProblem || k.State == BindingState.Fallback))
        {
            var details = Of("有快捷键需要处理，点击查看分配状态", "A shortcut needs attention. Review bindings");
            content.Children.Add(_k.Button(Glyph.AlertCircle, details, details, () => Switch(Section.Keys), Tone.Warning));
        }
        if (_session.Recent.HasStorageError)
            content.Children.Add(_k.Text(Of("无法同步本地截图历史。请检查模组数据目录的权限和空间。", "Could not sync local history. Check permissions and available space."), 12, _k.Danger, wrap: true));
        return content;
    }

    private Button Launch(Command command, Swatch colors, string title, string subtitle)
    {
        var active = _session.Keys.Bindings.GetValueOrDefault(command);
        var label = active.Label ?? "—";
        var key = _k.Keycap(label);
        key.Background = colors.Tint;
        key.BorderBrush = _k.Line;
        key.CornerRadius = new CornerRadius(7);
        key.HorizontalAlignment = HorizontalAlignment.Left;
        key.MaxWidth = _isStacked ? 112 : 135;
        if (key.Child is TextBlock text) text.Foreground = colors.Ink;
        HintTip.Set(key, label);
        var name = _k.Text(title, _isStacked ? 15 : 17, _k.Ink, FontWeight.SemiBold);
        var hint = _k.Text(subtitle, 12, _k.Muted, FontWeight.Normal, wrap: true);
        hint.MaxLines = 2;
        var picture = Brand.Illustration(command.ToString(), _isStacked ? 52 : 100).Named("Art." + command);
        var shape = new Panel();
        var button = _k.Surface(shape, title, () => _session.Execute(command, true)).Named("Launch." + command);
        button.Classes.Add("framelet-lift");
        var fill = Wash(_k.IsDark ? _k.Paper : _k.Glass, colors.Tint);
        var textArea = _isStacked ? Col(3, name, hint) : Col(13, key, Col(5, name, hint));
        textArea.VerticalAlignment = VerticalAlignment.Center;
        var content = _isStacked ? Columns("Auto,*,Auto", 12, picture, textArea, key) : Columns("*,Auto", 4, textArea, picture);
        content.Margin = _isStacked ? new Thickness(12, 7, 14, 7) : new Thickness(17, 14, 12, 14);
        var wash = new Border { Background = fill, CornerRadius = new CornerRadius(17), Child = content, ClipToBounds = true };
        var frame = new Border { BorderThickness = new Thickness(1.25), BorderBrush = _k.IsDark ? colors.Tint : _k.Line, CornerRadius = new CornerRadius(17), IsHitTestVisible = false };
        shape.Children.AddRange([wash, frame]);
        button.CornerRadius = new CornerRadius(17);
        _k.Motion.Outline(frame);
        button.PointerEntered += (_, _) => frame.BorderBrush = colors.Solid;
        button.PointerExited += (_, _) => frame.BorderBrush = _k.IsDark ? colors.Tint : _k.Line;
        button.SizeChanged += (_, e) =>
        {
            if (!_isStacked) picture.Width = Math.Clamp((e.NewSize.Width - 165) * .72, 61, 108);
            picture.Height = picture.Width * 112 / 136;
        };
        return button;
    }

    private Control Keys()
    {
        var content = Col(5);
        foreach (var command in Enum.GetValues<Command>())
        {
            if (!_session.Keys.Bindings.TryGetValue(command, out var binding)) continue;
            var label = _k.Text(Shortcuts.Title(command), 13.5, _k.Ink, FontWeight.SemiBold);
            var info = _k.Text(binding.Explanation, 12, binding.HasProblem ? _k.Danger : _k.Muted, wrap: true);
            var row = Columns("*,Auto", 10, Col(3, label, info), _k.Keycap(binding.Label));
            content.Children.Add(row.Margin(4, 7));
            content.Children.Add(_k.Divider());
        }
        content.Children.Add(_k.Text(Of("在模组设置中改键或留空禁用。Mac 键盘可能需要同时按 Fn。", "Change or clear bindings in mod settings. Mac keyboards may require Fn."), 12, _k.Muted, wrap: true).Margin(4, 8));
        var hints = Col(6,
            _k.Text(Of("编辑时", "While editing"), 14, _k.Ink, FontWeight.SemiBold),
            _k.Text(Of("拖动选区或边角进行调整。方向键微调，Shift 加速，Ctrl + 方向键调整边长。按住空格拖动画布，滚轮缩放，F4 隐藏或恢复工具条。",
                "Drag a region or its corners. Arrows nudge, Shift accelerates, Ctrl + arrows resize. Hold Space to pan, scroll to zoom, F4 toggles tools."), 12.5, _k.Muted, wrap: true),
            _k.Text(Of("贴图时", "On a pin"), 14, _k.Ink, FontWeight.SemiBold).Margin(0, 4),
            _k.Text(Of("滚轮缩放，Ctrl / ⌘ + 滚轮调透明度。1、2 旋转，3、4 翻转，0 还原。Space 重新标注，A 提问，P 穿透。在本页「贴图」恢复交互。",
                "Wheel zooms. Ctrl / ⌘ + wheel changes opacity. 1–2 rotate, 3–4 flip, 0 resets. Space edits, A asks, P passes clicks through. Restore from Pins."), 12.5, _k.Muted, wrap: true));
        return Col(13, _k.Card(content), _k.Card(hints));
    }

    private Control ClipboardPage()
    {
        var shelf = _session.Clipboard;
        if (!shelf.IsEnabled) return Empty(Glyph.ClipboardList, Of("剪贴板历史已关闭", "Clipboard history is off"),
            Of("仍可贴出当前剪贴板。已收藏的内容保留在本机，重新开启历史后可查看。", "You can still pin the current clipboard. Re-enable history to see favorites saved on this device."));
        var history = shelf.History;
        var regular = history.Items.Count - history.StarCount;
        var state = shelf.IsPaused ? Of("已暂停", "Paused") : Of("普通记录", "Recent");
        var status = _k.Text($"{state}   ·   {regular} / {_session.Settings.ClipboardCount}", 13, _k.Muted, FontWeight.Medium);
        var favorites = _k.Button(Glyph.Star, Of($"收藏 {history.StarCount}", $"Saved {history.StarCount}"),
            _onlyFavorites ? Of("显示全部记录", "Show all entries") : Of("仅显示本机收藏", "Show local favorites only"), () =>
            {
                _onlyFavorites = !_onlyFavorites;
                _visibleClips = 12;
                _confirmClear = false;
                Queue();
            }, _onlyFavorites ? Tone.Accent : Tone.Soft).Named("ClipboardStarred");
        var pause = _k.Button(shelf.IsPaused ? Glyph.PlayerPlay : Glyph.PlayerPause, shelf.IsPaused ? Of("继续", "Resume") : Of("暂停", "Pause"),
            shelf.IsPaused ? Of("继续记录", "Resume collection") : Of("暂停记录", "Pause collection"),
            () => shelf.SetPaused(!shelf.IsPaused), Tone.Soft);
        if (regular == 0) _confirmClear = false;
        var clear = _k.Button(Glyph.Trash, _confirmClear ? Of("确认清空", "Confirm") : Of("清空", "Clear"), ClipboardActions.ClearLabel, () =>
        {
            if (_confirmClear) shelf.Clear();
            _confirmClear = !_confirmClear;
            Queue();
        }, _confirmClear ? Tone.Warning : Tone.Soft).Named("ClearClipboard");
        clear.IsEnabled = !_onlyFavorites && regular > 0;
        var bar = Columns("*,Auto,Auto,Auto", 6, status, favorites, pause, clear);
        var choose = _k.Button(Glyph.Search, Of("选择历史内容", "Search history"), Of("打开剪贴板列表", "Open clipboard picker"), () => _session.Execute(Command.PasteHistory, true), Tone.Soft);
        var pin = _k.Button(Glyph.Pin, Of("选择历史贴图", "Pin from history"), Of("选择一条并贴图", "Pin a selected entry"), () => _session.Execute(Command.PinHistory, true), Tone.Solid).Named("OpenPinHistory");
        var hint = _confirmClear ? Of("只清空普通记录，保留本机收藏。", "Clear unstarred entries only. Favorites stay on this device.") :
            shelf.FavoriteStatus ?? Of("点星标保存到本机，重启后仍可使用。普通记录只存内存。复制敏感信息前请暂停记录。",
                "Star an entry to keep it on this device after restart. Other entries stay in memory. Pause before copying sensitive data.");
        var text = _k.Text(hint, 12, shelf.HasFavoriteError || _confirmClear ? _k.Danger : _k.Muted, wrap: true).Named("ClipboardStatus");
        var content = Col(12, bar, Columns("*,*", 8, choose, pin), text);
        if (_onlyFavorites && history.StarCount == 0) content.Children.Add(Empty(Glyph.Star, Of("暂无收藏", "No favorites yet"),
            Of("再次点击「收藏」显示全部记录，再点记录旁的星标。", "Select Saved again to show all entries, then click the star beside an item.")));
        else if (history.Items.Count == 0) content.Children.Add(Empty(Glyph.ClipboardText, Of("暂无记录", "Clipboard is empty"),
            Of("新复制的文字、图片和颜色会出现在这里。", "New text, images and colors will appear here.")));
        var items = _onlyFavorites ? history.Items.Where(history.IsStarred) : history.Items;
        var index = 0;
        foreach (var entry in items.Take(_visibleClips))
        {
            var visual = Visual(entry, 44, 60);
            var title = entry.Kind == ClipKind.Image ? Of("图片 ", "Image ") + entry.Dimensions : entry.Preview;
            var details = Col(4, _k.Text(title, 13, _k.Ink, FontWeight.Medium), _k.Text(entry.Time.LocalDateTime.ToString("g"), 11.5, _k.Muted));
            var starred = history.IsStarred(entry);
            var star = ClipboardActions.StarButton(_k, starred, () => shelf.ToggleStar(entry), false).Named("ClipboardStar." + index);
            var actions = Row(1, star, Small(Glyph.Copy, Of("复制", "Copy"), () => _session.Use(entry, PinAction.Copy)).Named("ClipboardCopy." + index),
                Small(Glyph.Pin, Of("贴图", "Pin"), () => _session.Use(entry, PinAction.Clone)),
                Small(Glyph.X, ClipboardActions.RemoveLabel(starred), () => shelf.Forget(entry)).Named("ClipboardRemove." + index));
            var row = _k.Card(Columns("Auto,*,Auto", 10, visual, details.CenterLeft(), actions), 11, 9);
            RevealTile(row, "history/" + entry.Id, index++);
            content.Children.Add(row);
        }
        if (index < (_onlyFavorites ? history.StarCount : history.Items.Count))
            content.Children.Add(_k.Button(Glyph.ChevronDown, Of("显示更多", "Show more"), Of("显示更多", "Show more"),
                () => { _visibleClips += 12; Queue(); }, Tone.Soft).Named("MoreClipboard"));
        return content;
    }

    private Control Recents()
    {
        var items = _session.Recent.History.Items;
        _selected.RemoveAll(key => items.All(i => i.Id != key));
        var isDisk = _session.Settings.CanPersistHistory && _session.Settings.HistoryLimit > 0;
        var state = isDisk ? Of("本机历史", "On this device") : Of("仅保存在内存", "In memory only");
        var caption = Row(7, _k.Icon(isDisk ? Glyph.DeviceFloppy : Glyph.ShieldCheck, 15, _k.Muted),
            _k.Text($"{state}   ·   {items.Count} / {_session.Settings.HistoryLimit}", 12, _k.Muted));
        if (items.Count == 0)
        {
            var hint = _session.Settings.HistoryLimit == 0 ? Of("截图历史已关闭，可在设置中调整保留数量。", "History is off. Adjust the retention limit in settings.") :
                Of("完成复制、保存、贴图或提问后，在这里重新编辑或拼接截图。", "Copy, save, pin or ask about a capture to find it here for editing and stitching.");
            return Col(12, caption, Empty(Glyph.PhotoScan, Of("还没有截图", "No captures yet"), hint));
        }
        var clear = _k.Button(Glyph.Trash, _confirmClear ? Of("确认清空", "Confirm clear") : Of("清空", "Clear"), Of("清空最近截图", "Clear recent images"), () =>
        {
            if (_confirmClear) _session.Recent.Clear();
            _confirmClear = !_confirmClear;
            Queue();
        }, _confirmClear ? Tone.Warning : Tone.Plain, 28, 15);
        var content = Col(11, Columns("*,Auto", 8, caption, clear));
        if (_selected.Count != 0)
        {
            var join = CombineBar(items);
            content.Children.Add(join);
            if (!_joining) _k.Motion.Enter(join, y: -4, scale: .99, duration: 158);
        }
        _joining = _selected.Count != 0;
        var tiles = Tiles();
        foreach (var entry in items.Take(_visibleCount))
        {
            var order = _selected.IndexOf(entry.Id);
            var tick = _k.Button(order >= 0 ? Glyph.CircleCheck : Glyph.Circle, order >= 0 ? (order + 1).ToString() : null, Of("按选择顺序拼图", "Select in join order"), () =>
            {
                if (!_selected.Remove(entry.Id)) _selected.Add(entry.Id);
                Refresh();
            }, order >= 0 ? Tone.Accent : Tone.Soft, 26, 15).Named("Choose." + tiles.Children.Count);
            tick.HorizontalAlignment = HorizontalAlignment.Left;
            tick.VerticalAlignment = VerticalAlignment.Top;
            tick.Margin = new Thickness(7);
            var preview = _k.Surface(Visual(entry, 137), Of("重新编辑", "Edit again"), () => _session.Use(entry, PinAction.Edit));
            var image = new Panel { Children = { preview, tick } };
            var line = Columns("*,Auto", 4, _k.Text(entry.Dimensions + " px", 12, _k.Ink, FontWeight.SemiBold),
                _k.Text(entry.Time.LocalDateTime.ToString("MM/dd HH:mm"), 11.5, _k.Muted));
            var commands = Row(3,
                Small(Glyph.Copy, Of("复制", "Copy"), () => _session.Use(entry, PinAction.Copy)),
                Small(Glyph.Pin, Of("贴图", "Pin"), () => _session.Use(entry, PinAction.Clone)),
                Small(Glyph.PhotoEdit, Of("标注", "Annotate"), () => _session.Use(entry, PinAction.Edit)),
                Small(Glyph.Sparkles, Of("提问", "Ask"), () => _session.Use(entry, PinAction.Ask), Tone.Accent));
            var actions = Columns("*,Auto", 4, commands, Small(Glyph.Trash, Of("移除", "Remove"), () => _session.Recent.History.Forget(entry.Id)));
            var card = _k.Card(Col(8, image, line.Margin(3), actions), 15, 9);
            if (order >= 0) { card.BorderBrush = _k.Accent; card.Background = _k.Tint; }
            else
            {
                _k.Motion.Outline(card);
                card.PointerEntered += (_, _) => card.BorderBrush = _k.Accent;
                card.PointerExited += (_, _) => card.BorderBrush = _k.Line;
            }
            AddTile(tiles, card, "capture/" + entry.Id);
        }
        content.Children.Add(tiles);
        if (items.Count > _visibleCount) content.Children.Add(_k.Button(Glyph.ChevronDown, Of("显示更多", "Show more"), Of("显示更多", "Show more"), () =>
        {
            _visibleCount += 12;
            Refresh();
        }, Tone.Soft));
        return content;
    }

    private Control CombineBar(IReadOnlyList<Clip> items)
    {
        var panel = new WrapPanel();
        var labels = _k.Text(Of($"已选 {_selected.Count} 张", $"{_selected.Count} selected"), 12.5, _k.Accent, FontWeight.SemiBold);
        void Join(bool across) => _session.Join(_selected.Select(key => items.First(i => i.Id == key)).ToArray(), across, _gap);
        var row = _k.Button(Glyph.Columns, Of("横拼", "Side by side"), Of("左右拼接", "Join horizontally"), () => Join(true), Tone.Accent, 30, 15);
        var column = _k.Button(Glyph.LayoutRows, Of("竖拼", "Stack"), Of("上下拼接", "Join vertically"), () => Join(false), Tone.Accent, 30, 15);
        row.IsEnabled = column.IsEnabled = _selected.Count >= 2;
        var gap = _k.Button(null, Of($"间距 {_gap} px", $"Gap {_gap} px"), Of("切换拼图间距", "Cycle spacing"), () =>
        {
            _gap = _gap switch { 0 => 8, 8 => 16, 16 => 32, _ => 0 };
            Refresh();
        }, Tone.Soft, 30);
        var cancel = Small(Glyph.X, Of("取消选择", "Deselect"), () => { _selected.Clear(); Refresh(); });
        panel.Children.AddRange([labels.Margin(8, 5), row.Margin(3, 2), column.Margin(3, 2), gap.Margin(3, 2), cancel]);
        return _k.Card(panel, 11, 6);
    }

    private Control Pins()
    {
        var board = _session.Board;
        if (board.Pins.Count == 0) return Empty(Glyph.Pin, Of("没有打开的贴图", "No open pins"),
            Of("使用快捷贴图，或从历史中选一张。即使隐藏或开启穿透，也能在这里找回。", "Pin your clipboard or a recent item. Hidden and click-through pins remain accessible here."));
        var show = board.Pins.Any(p => p.IsHidden || p.IsThrough);
        var toggle = _k.Button(show ? Glyph.Eye : Glyph.EyeOff, show ? Of("全部恢复", "Restore all") : Of("全部隐藏", "Hide all"),
            Of("切换所有贴图", "Toggle pins"), board.ToggleAll, Tone.Accent);
        var clear = _k.Button(Glyph.X, _confirmPins ? Of("确认关闭", "Confirm") : Of("全部关闭", "Close all"), Of("关闭全部贴图", "Close all pins"), () =>
        {
            if (_confirmPins) board.DismissAll();
            _confirmPins = !_confirmPins;
            Queue();
        }, _confirmPins ? Tone.Warning : Tone.Soft);
        var tiles = Tiles();
        foreach (var pin in board.Pins)
        {
            var restore = pin.IsThrough || pin.IsHidden;
            var status = pin.IsThrough ? Of("穿透", "Click-through") : pin.IsHidden ? Of("已隐藏", "Hidden") : pin.Topmost ? Of("已置顶", "On top") : Of("普通", "Normal");
            var preview = _k.Surface(Visual(pin.Picture, 128), Of("恢复交互", "Restore input"), pin.RestoreInput);
            var info = Columns("Auto,*", 6, _k.Text(status, 12, restore ? _k.Danger : _k.Accent, FontWeight.SemiBold),
                _k.Text($"{pin.Picture.Dimensions}  ·  {pin.ImageOpacity:P0}", 11.5, _k.Muted));
            var commands = Row(3,
                Small(restore ? Glyph.Eye : Glyph.EyeOff, restore ? Of("恢复", "Restore") : Of("隐藏", "Hide"), pin.ToggleVisibility, Tone.Accent),
                Small(Glyph.Restore, Of("重置变换", "Reset"), pin.Reset),
                Small(Glyph.Copy, Of("复制", "Copy"), () => _session.UsePin(pin, PinAction.Copy)),
                Small(Glyph.Sparkles, Of("提问", "Ask"), () => _session.UsePin(pin, PinAction.Ask)));
            AddTile(tiles, _k.Card(Col(9, preview, info.Margin(4), Columns("*,Auto", 4, commands, Small(Glyph.X, Of("关闭", "Close"), pin.Dismiss))), 14, 9), "pin/" + pin.GetHashCode());
        }
        return Col(12, Row(7, toggle, clear), tiles);
    }

    private Grid Tiles() => new Grid
    {
        ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", _columns))),
        RowSpacing = 12, ColumnSpacing = 12
    }.Named("Tiles");

    private void RevealTile(Control host, string key, int index)
    {
        _tileKeys.Add(key);
        if (!_previousKeys.Contains(key)) _k.Motion.Enter(host, y: 5, scale: .99, delay: Math.Min(6, index) * 12, duration: 187);
    }

    private void AddTile(Grid tiles, Control body, string key)
    {
        var card = new Border { Child = body };
        var index = tiles.Children.Count;
        RevealTile(card, key, index);
        var column = index % _columns;
        if (column == 0) tiles.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetColumn(card, column);
        Grid.SetRow(card, index / _columns);
        tiles.Children.Add(card);
    }

    private Border Visual(Clip entry, double height, double? width = null)
    {
        var panel = new Border { Height = height, CornerRadius = new CornerRadius(9), ClipToBounds = true, Background = _k.Ground };
        if (width is { } fixedWidth) panel.Width = fixedWidth;
        if (entry.Thumbnail is { } bytes)
        {
            _visibleImages.Add(entry.Id);
            if (!_previews.TryGetValue(entry.Id, out var thumbnail))
            {
                using var stream = new MemoryStream(bytes, false);
                thumbnail = new Bitmap(stream);
                _previews.Add(entry.Id, thumbnail);
            }
            panel.Child = new Image { Source = thumbnail, Stretch = Stretch.Uniform }.Named("HubPreview");
        }
        else if (entry.Kind == ClipKind.Color) panel.Background = Brush(entry.Color);
        else panel.Child = _k.Icon(Glyph.ClipboardText, 20, _k.Muted);
        return panel;
    }

    private Control Empty(Glyph icon, string title, string hint)
    {
        var caption = _k.Text(hint, 13, _k.Muted, wrap: true);
        caption.MaxWidth = 410;
        caption.TextAlignment = TextAlignment.Center;
        var art = icon == Glyph.PhotoScan ? (Control)Brand.Illustration("Capture", 104) : icon == Glyph.Pin ? Brand.Illustration("Pin", 96) : _k.Icon(icon, 36, _k.Accent);
        var stack = Col(10, art.Center(), _k.Text(title, 16, _k.Ink, FontWeight.SemiBold).Center(), caption.Center());
        if (icon == Glyph.PhotoScan || icon == Glyph.Pin)
        {
            var label = icon == Glyph.PhotoScan ? Of("开始截图", "Start a capture") : Of("贴出剪贴板", "Pin clipboard");
            stack.Children.Add(_k.Button(icon == Glyph.PhotoScan ? Glyph.Screenshot : Glyph.Pin, label, label,
                () => _session.Execute(icon == Glyph.PhotoScan ? Command.Capture : Command.Pin, true), Tone.Solid, 36).Center().Margin(0, 6));
        }
        return _k.Card(stack.Margin(10, 22), 18, 12);
    }

    private Button Small(Glyph icon, string name, Action action, Tone tone = Tone.Plain) => _k.Button(icon, null, name, action, tone, 30, 16);

    private void ReleaseImages()
    {
        _visibleImages.Clear();
        foreach (var bitmap in _previews.Values) bitmap.Dispose();
        _previews.Clear();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _session.Changed -= Queue;
        _session.Recent.History.Changed -= Queue;
        _session.Clipboard.History.Changed -= ClipboardChanged;
        _session.Clipboard.StatusChanged -= ClipboardChanged;
        _k.Motion.ClearOutgoing(_body);
        _body.Children.Clear();
        _tileKeys.Clear();
        _previousKeys.Clear();
        ReleaseImages();
    }

    private enum Section { Recent, Pins, Clipboard, Keys }
}

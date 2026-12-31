using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Everywhere.Chat;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal enum EditorAction { Copy, Pin, Save, SaveAs, Ask, Color, Scroll, Style, Attach }
internal sealed record EditorResult(EditorAction Action, Clip? Image, Box Selection, Question? Question = null, string? Color = null, ScrollSeed? Scroll = null, PageRender? Export = null, SKBitmap? Sample = null);
internal sealed record ScrollSeed(Scene Source, FrameStyle Style);

internal sealed partial class EditorWindow : Window
{
    public Task Pending { get; private set; } = Task.CompletedTask;
    public Box Selection => _canvas.Scene.Crop;
    public PixelRect? DesktopBounds => _desktop;
    public Box SourceSize => _canvas.Document.Image;
    public event Action<CaptureMode, PixelPoint?>? SwitchRequested;
    public event Action<bool>? TextInputModeChanged;

    private readonly FrameletSettings _settings;
    private readonly Kit _k;
    private readonly PixelCanvas _canvas;
    private readonly Panel _layers;
    private readonly Canvas _floating = new();
    private PixelRect? _desktop;
    private readonly DisplayCover? _display;
    private bool _isTyping;
    private readonly Func<EditorWindow, EditorResult, CancellationToken, Task<bool>> _deliver;
    private readonly Func<AssistantLabel> _assistant;
    private readonly Func<ChatNavigationSnapshot>? _captureNavigation;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Border _status = new() { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly bool _attach;
    private bool _askFirst, _scrollFirst, _dismissing, _closing;
    private readonly bool _isNewCapture;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private QuestionPanel? _ask;
    private QuestionDraft? _draft;
    private FramePanel? _framePanel;
    private FrameStyle _style;
    private Border? _textEditor;
    private TextBox? _textEntry;
    private SKPoint _textOrigin;
    private int _textIndex;
    private bool _isBusy, _isClosed, _hasCompleted, _isChromeHidden;
    private CancellationTokenSource? _action;

    public EditorWindow(SKBitmap source, FrameletSettings settings, Func<AssistantLabel> assistant,
        Func<EditorWindow, EditorResult, CancellationToken, Task<bool>> deliver, PixelRect? desktop = null,
        Box? hint = null, bool askFirst = false, bool scrollFirst = false, bool isNewCapture = false, double scaling = 1, bool attach = false,
        Func<ChatNavigationSnapshot>? captureNavigation = null)
    {
        _k = Kit.For(settings);
        _settings = settings;
        _assistant = assistant;
        _captureNavigation = captureNavigation;
        _deliver = deliver;
        _desktop = desktop;
        _askFirst = askFirst;
        _attach = attach;
        _scrollFirst = scrollFirst;
        _isNewCapture = isNewCapture;
        var frozen = desktop is not null;
        _canvas = new PixelCanvas(source, settings, frozen, _k) { WindowHint = hint }.Named("Canvas");
        Title = Of("帧贴 · 编辑截图", "Framelet · Edit image");
        RequestedThemeVariant = _k.Theme;
        Background = _k.Ground;
        Width = 1080;
        Height = 720;
        MinWidth = 460;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (desktop is { } bounds) _display = new DisplayCover(this, bounds, scaling);
        _toolLayout = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), RowDefinitions = new RowDefinitions("Auto"), RowSpacing = 5 };
        _actions = Row(2);
        _undo = _k.Button(Glyph.ArrowBackUp, null, Of("撤销  ⌘ / Ctrl + Z", "Undo  ⌘ / Ctrl + Z"), () => _canvas.Undo(), height: 32).Named("Undo");
        _redo = _k.Button(Glyph.ArrowForwardUp, null, Of("重做  ⌘ / Ctrl + Shift + Z", "Redo  ⌘ / Ctrl + Shift + Z"), () => _canvas.Undo(true), height: 32).Named("Redo");
        _zoom = _k.Text("", 11.5, _k.Muted, FontWeight.Medium);
        _style = isNewCapture ? FrameStyle.ForCapture(settings) : FrameStyle.From(settings) with { Enabled = false };
        _canvas.Style = _style;
        _decorate = _k.Button(Glyph.Polaroid, null, Of("美化截图  G", "Frame your capture  G"), () => Submit(EditorAction.Style), height: 32).Named("Style");
        _askButton = CreateAskButton();
        _bar = Tools();
        _size = _k.Text("", 12, _k.Ink, FontWeight.Medium);
        _fill = _k.Button(Glyph.Paint, null, Of("切换填充或文字描边", "Toggle fill or text outline"), FillOrOutline, height: 26, iconSize: 15).Named("Fill");
        _hex = _k.Input("#RRGGBB").Named("Hex");
        _reverse = _k.Button(Glyph.ArrowsExchange, null, Of("箭头反向  X", "Reverse arrow  X"), _canvas.ReverseArrow,
            height: 26, iconSize: 15).Named("ReverseArrow");
        _duplicate = _k.Button(Glyph.CopyPlus, null, Of("复制标注  ⌘ / Ctrl + D", "Duplicate annotation  ⌘ / Ctrl + D"), _canvas.DuplicateSelected,
            height: 26, iconSize: 15).Named("DuplicateMark");
        _delete = _k.Button(Glyph.Trash, null, Of("删除标注  Delete", "Delete annotation  Delete"), _canvas.DeleteSelected,
            Tone.Warning, 26, 15).Named("DeleteMark");
        _palette = Palette();
        _guide = _k.Button(Glyph.Grid3x3, null, Of("三分构图线  F5", "Rule of thirds  F5"), _canvas.ToggleGuides, height: 29, iconSize: 16).Named("Guides");
        _smaller = _k.Button(Glyph.ZoomOut, null, Of("缩小", "Zoom out"), () => _canvas.Zoom(.8), height: 28, iconSize: 16).Named("ZoomOut");
        _top = Header(frozen);
        _hints = Hints();
        _floating.Children.AddRange([_top, _bar, _palette]);
        _layers = new Panel { Background = Background, ClipToBounds = true, Children = { _canvas, _hints, _floating, _status } };
        if (_canvas.IsLongPage)
        {
            _pageRail = new PageRail(_canvas, _k);
            _layers.Children.Insert(1, _pageRail);
        }
        Content = _layers.Named("Editor");
        _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); _k.Motion.Present(_status, false, y: -4); };
        _canvas.Changed += RefreshTools;
        _canvas.ViewChanged += () =>
        {
            if (_isClosed || _dismissing) return;
            RefreshZoom();
            if (_canvas.IsFrozen) Reposition();
        };
        _canvas.ColorSampled += color => { InkChange(_canvas.Ink with { Color = color }); Choose(Tool.Pen); };
        _canvas.SelectionCompleted += Selected;
        _canvas.SizeStep += Adjust;
        _canvas.TextRequested += StartText;
        _canvas.CancelRequested += Cancel;
        _canvas.CopyRequested += () => Submit(EditorAction.Copy);
        AddHandler(KeyDownEvent, KeyDownEditor, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, DismissAskMenuOutside, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, (_, e) => { if (e.Source is TextBox) SetInputLayer(true); }, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, (_, e) =>
        {
            if (e.Source is TextBox && _ask is null && _textEntry is null) SetInputLayer(false);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyUpEvent, (_, e) => { if (e.Key == Key.Space) _canvas.IsPanning = false; }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => { _canvas.IsPanning = false; CloseAskMenu(); };
        var firstOpen = true;
        Opened += (_, _) =>
        {
            _canvas.Focus();
            if (!firstOpen) return;
            firstOpen = false;
            if (frozen) _canvas.Shade(true);
            RefreshTools();
            if (!frozen && (_askFirst || _scrollFirst || _isNewCapture)) Dispatcher.UIThread.Post(Selected);
        };
        SizeChanged += (_, _) => { CloseAskMenu(); Reposition(); };
        Closing += (_, _) => _closing = true;
        Closed += (_, _) =>
        {
            _isClosed = true;
            CloseAskMenu();
            _lifetime.Cancel();
            _statusTimer.Stop();
            _ask?.Dispose();
            _framePanel?.Dispose();
            _canvas.Dispose();
            _lifetime.Dispose();
        };
        RefreshTools();
        // A frozen desktop is the first frame. Only chrome and shade animate over it.
        if (!frozen) _k.Motion.Enter(_canvas, y: 3, scale: .99, duration: 201);
        if (_top.IsVisible) _k.Motion.Enter(_top, y: -5, scale: .985, duration: 180);
        if (_hints.IsVisible) _k.Motion.Enter(_hints, y: 5, delay: 24, duration: 195);
        if (_bar.IsVisible) _k.Motion.Enter(_bar, y: 4, scale: .99, duration: 165);
    }

    // Preserve in-progress annotations if the captured display disconnects or changes size.
    public void DetachDisplay(PixelRect work, double density)
    {
        if (_desktop is null || _isClosed) return;
        _display?.Retire();
        _desktop = null;
        _screenTools.IsVisible = false;
        if (_scrollButton is not null) HintTip.Set(_scrollButton, Of("逐帧接图  J", "Stitch manually  J"));
        Topmost = false;
        CanResize = true;
        ShowInTaskbar = true;
        WindowDecorations = WindowDecorations.Full;
        MinWidth = Math.Min(460, work.Width / density);
        MinHeight = Math.Min(320, work.Height / density);
        Width = Math.Clamp(work.Width / density * .82, MinWidth, 1080);
        Height = Math.Clamp(work.Height / density * .8, MinHeight, 720);
        Position = new PixelPoint(work.Center.X - (int)(Width * density / 2), work.Center.Y - (int)(Height * density / 2));
        _canvas.DetachDisplay();
        Notice(Of("显示器布局已变化，截图和标注已保留在编辑器中。", "Display layout changed. Your image and annotations are safe in the editor."));
    }

    public void SwitchDisplay(PixelPoint target)
    {
        if (_isBusy || _isClosed || _canvas.IsDragging || _isTyping || _framePanel is not null || _ask is not null) return;
        if (_canvas.Scene.Crop.HasArea || _canvas.Scene.Marks.Length > 0)
        {
            Notice(Of("请先完成当前截图，或清除标注并右键取消框选后切换屏幕。", "Finish your capture or clear the marks and selection before switching displays."));
            return;
        }
        SwitchRequested?.Invoke(CaptureMode.Freeze, target);
    }

    private void Switch(CaptureMode mode)
    {
        if (_desktop is null) return;
        if (_isBusy || _isClosed || _canvas.Document.Current.Marks.Length > 0)
        {
            Notice(Of("请先保存或清除已有标注。", "Save or clear the annotations first."));
            return;
        }
        SwitchRequested?.Invoke(mode, null);
    }

    private void SelectAll()
    {
        _canvas.Select(_canvas.Document.Image);
        Selected();
    }

    private void Selected()
    {
        if (_hasCompleted || _isClosed || !_canvas.Scene.Crop.HasArea) return;
        _hasCompleted = true;
        _k.Motion.Present(_status, false);
        if (_askFirst) Ask();
        else if (_scrollFirst) StartScroll();
        else if (_isNewCapture && !_attach)
        {
            switch (_settings.AfterCapture)
            {
                case Services.Completion.Copy: Submit(EditorAction.Copy); break;
                case Services.Completion.Pin: Submit(EditorAction.Pin); break;
                case Services.Completion.Save: Submit(EditorAction.Save); break;
            }
        }
    }

    public void Shortcut(CommandKey key)
    {
        if (_isClosed || _dismissing || _isBusy || _textEntry is not null || _ask is not null || _framePanel is not null) return;
        if (!_canvas.Scene.Crop.HasArea)
        {
            if (key == CommandKey.Capture) SelectAll();
            else if (key is CommandKey.Scroll or CommandKey.Ask)
            {
                _hasCompleted = false;
                _scrollFirst = key == CommandKey.Scroll;
                _askFirst = !_scrollFirst;
                Notice(_scrollFirst ? Of("拖动框选后开始长截图", "Select the scrolling area to start") : Of("拖动框选后提问", "Select an area to ask about"));
            }
            else Notice(Of("请先拖动框选。", "Select an area first."));
            return;
        }
        if (key == CommandKey.Scroll) StartScroll();
        else if (key == CommandKey.Ask) Ask();
        else Submit(key == CommandKey.Pin ? EditorAction.Pin : EditorAction.Copy);
    }

    // A screen-saver-level overlay sits above IME candidate windows. Demote it before
    // focusing an input, retaining both the frozen pixels and their native geometry.
    private void SetInputLayer(bool typing)
    {
        if (_desktop is null || _isClosed || _isTyping == typing) return;
        _isTyping = typing;
        Topmost = !typing;
        TextInputModeChanged?.Invoke(typing);
        _display?.Recheck();
    }

    private void KeyDownEditor(object? sender, KeyEventArgs e)
    {
        if (_isClosed || _dismissing || e.Handled) return;
        if (IsComposing(FocusManager?.GetFocusedElement() as TextBox))
        {
            // Native candidate navigation runs first. A remaining Tab must not move focus away.
            if (e.Key == Key.Tab && _ask is not null) e.Handled = true;
            return;
        }
        var key = e.Key;
        if (HandleAskMenuKey(key, e.KeyModifiers)) { e.Handled = true; return; }
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var primary = (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0;
        if (key == Key.Escape)
        {
            if (_isBusy) _action?.Cancel();
            else if (_canvas.IsDragging) { _canvas.AbortGesture(); RefreshTools(); }
            else if (_ask is not null) { if (!_ask.Back()) EndAsk(); }
            else if (_framePanel is not null) EndFrame();
            else if (_textEditor is not null) EndText(false);
            else if (_hex.IsFocused) _canvas.Focus();
            else if (_canvas.Selected >= 0) _canvas.SetTool(Tool.Select);
            else Cancel();
            e.Handled = true;
            return;
        }
        if (_isBusy) return;
        if (_framePanel is not null)
        {
            if (key == Key.Enter) { _framePanel.Apply(); e.Handled = true; }
            return;
        }
        if (_ask is not null)
        {
            if (key == Key.Enter) e.Handled = _ask.HandleEnter(e.KeyModifiers);
            else if (key is Key.Tab or Key.F6) e.Handled = _ask.HandleNavigation(key, e.KeyModifiers);
            return;
        }
        if (_textEditor is not null)
        {
            if (key == Key.Enter && !shift) { EndText(true); e.Handled = true; }
            return;
        }
        if (_hex.IsFocused)
        {
            if (key == Key.Enter) { _canvas.Focus(); e.Handled = true; }
            return;
        }
        if (_canvas.IsDragging) return;
        if (key is Key.Left or Key.Up or Key.Right or Key.Down)
        {
            var step = shift ? 10 : 1;
            _canvas.Nudge(key == Key.Left ? -step : key == Key.Right ? step : 0, key == Key.Up ? -step : key == Key.Down ? step : 0, primary);
        }
        else if (primary)
        {
            switch (key)
            {
                case Key.Z: _canvas.Undo(shift); break;
                case Key.Y: _canvas.Undo(true); break;
                case Key.A: SelectAll(); break;
                case Key.C: Submit(EditorAction.Copy); break;
                case Key.S: Submit(shift ? EditorAction.SaveAs : EditorAction.Save); break;
                case Key.Enter: Ask(); break;
                case Key.D when _canvas.Selected >= 0: _canvas.DuplicateSelected(); break;
                case Key.Delete: _canvas.ClearMarks(); break;
                default: return;
            }
        }
        else if (e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            switch (key)
            {
                case Key.Enter: Submit(_attach ? EditorAction.Attach : EditorAction.Copy); break;
                case Key.F1: Shortcut(CommandKey.Capture); break;
                case Key.F2: Shortcut(CommandKey.Ask); break;
                case Key.F3: Shortcut(CommandKey.Pin); break;
                case Key.Space: _canvas.IsPanning = true; break;
                case Key.X when ActiveTool == Tool.Arrow: _canvas.ReverseArrow(); break;
                case Key.G: Submit(EditorAction.Style); break;
                case Key.J: Shortcut(CommandKey.Scroll); break;
                case Key.F5: _canvas.ToggleGuides(); break;
                case Key.F4: _isChromeHidden = !_isChromeHidden; RefreshTools(); break;
                case Key.C: Submit(EditorAction.Color); break;
                case Key.W when _desktop is not null: Switch(CaptureMode.Window); break;
                case Key.W when _canvas.IsLongPage: _canvas.ToggleWidth(); break;
                case Key.Home or Key.End or Key.PageUp or Key.PageDown when _canvas.IsLongPage: _canvas.Browse(key); break;
                case Key.D when _desktop is not null: Switch(CaptureMode.Element); break;
                case Key.Delete or Key.Back: _canvas.DeleteSelected(); break;
                case Key.D0 or Key.NumPad0: _canvas.ResetZoom(); break;
                case Key.Add or Key.OemPlus: _canvas.Zoom(1.25); break;
                case Key.Subtract or Key.OemMinus: _canvas.Zoom(.8); break;
                case Key.OemOpenBrackets: Adjust(-1); break;
                case Key.OemCloseBrackets: Adjust(1); break;
                default:
                    var match = Definitions().FirstOrDefault(t => t.Key == key);
                    if (match.Key == Key.None) return;
                    Choose(match.Tool);
                    break;
            }
        }
        else return;
        e.Handled = true;
    }

    private void StartText(SKPoint point, int index)
    {
        if (_textEntry is not null) return;
        _textOrigin = point;
        _textIndex = index;
        _textEntry = _k.Input(Of("输入文字 · Shift + Enter 换行", "Type text · Shift + Enter for newline"), true).Named("TextEntry");
        _textEntry.Height = 86;
        _textEntry.MaxLength = 4096;
        if (index >= 0) _textEntry.Text = _canvas.Scene.Marks[index].Text;
        var controls = Columns("*,Auto,Auto", 5, _k.Text(Of("文字标注", "Text label"), 12.5, _k.Muted, FontWeight.Medium),
            _k.Button(Glyph.X, null, Of("取消", "Cancel"), () => EndText(false), height: 28),
            _k.Button(Glyph.Check, Of("完成", "Done"), "Enter", () => EndText(true), Tone.Solid, 28));
        _textEditor = _k.Card(Col(7, _textEntry, controls), 12, 10, shadow: true);
        _textEditor.Width = Math.Min(325, ClientSize.Width - 25);
        var origin = _canvas.View.ToView(point);
        Place(_textEditor, Math.Clamp(origin.X - 8, 10, Math.Max(10, ClientSize.Width - _textEditor.Width - 10)),
            Math.Clamp(origin.Y + 10, 10, Math.Max(10, ClientSize.Height - 160)));
        _k.Motion.ClearOutgoing(_floating);
        _floating.Children.Add(_textEditor);
        _k.Motion.Enter(_textEditor, y: 4, scale: .988, duration: 160);
        _canvas.IsBlocked = true;
        RefreshTools();
        SetInputLayer(true);
        _textEntry.Focus();
        _textEntry.SelectAll();
    }

    private void EndText(bool accept)
    {
        if (_textEntry is null || _textEditor is null) return;
        var value = _textEntry.Text;
        _k.Motion.Retire(_floating, _textEditor);
        _textEntry = null;
        _textEditor = null;
        SetInputLayer(false);
        _canvas.IsBlocked = false;
        if (accept && !string.IsNullOrWhiteSpace(value)) _canvas.SetText(_textOrigin, _textIndex, value);
        _canvas.Focus();
        RefreshTools();
    }

    private void StartScroll() => Submit(EditorAction.Scroll);

    public void RestoreScroll(ScrollSeed seed, int offset)
    {
        var origin = seed.Source.Crop;
        var marks = seed.Source.Marks.Select(m => m.Translate(-origin.X, offset - origin.Y));
        _canvas.Document.Commit(new Scene(_canvas.Document.Image, [.. marks]));
        _canvas.Style = _style = seed.Style;
        _canvas.SetTool(Tool.Select);
        _hasCompleted = true;
    }

    private void ShowFrame(SKBitmap thumb, Box crop)
    {
        _k.Motion.ClearOutgoing(_layers);
        _framePanel = new FramePanel(_k, thumb, crop, _style, (value, remember) =>
        {
            _canvas.Style = _style = value;
            if (remember) value.Remember(_settings);
            EndFrame();
        }, EndFrame);
        _layers.Children.Insert(_layers.Children.Count - 1, _framePanel);
        _canvas.IsBlocked = true;
        RefreshTools();
    }

    private void EndFrame()
    {
        if (_framePanel is null) return;
        _k.Motion.Retire(_layers, _framePanel, _framePanel.Dispose, scrim: true);
        _framePanel = null;
        SetInputLayer(false);
        _canvas.IsBlocked = false;
        _canvas.Focus();
        RefreshTools();
    }

    private void Ask() => Submit(EditorAction.Ask);

    private ChatDestination? CaptureDestination() => _captureNavigation is null ? null : ChatDestination.Capture(_captureNavigation());

    private async Task ShowAskAsync(Clip clip, bool custom, ChatDestination? origin, CancellationToken token)
    {
        var image = await Task.Run(() => QuestionPanel.ReadPreview(clip), token);
        if (_isClosed || token.IsCancellationRequested) { image.Dispose(); return; }
        _k.Motion.ClearOutgoing(_layers);
        if (_draft?.ImageId != clip.Id) _draft = new QuestionDraft(clip.Id, _settings.DefaultRecipe, _settings.Chat);
        if (custom) _draft.Recipe = Recipe.Custom;
        try
        {
            _ask = new QuestionPanel(_k, _settings, clip, image, _assistant(), _draft,
                question => Submit(EditorAction.Ask, clip, question with { Origin = origin }), EndAsk);
        }
        catch { image.Dispose(); throw; }
        SetInputLayer(true);
        _layers.Children.Insert(_layers.Children.Count - 1, _ask);
        _canvas.IsBlocked = true;
        RefreshTools();
        Dispatcher.UIThread.Post(() => _ask?.FocusInput(), DispatcherPriority.Input);
    }

    private void EndAsk()
    {
        if (_ask is null || _isBusy) return;
        _k.Motion.Retire(_layers, _ask, _ask.Dispose, scrim: true);
        _ask = null;
        SetInputLayer(false);
        _canvas.IsBlocked = false;
        _canvas.Focus();
        RefreshTools();
    }

    private void Submit(EditorAction action, Clip? flattened = null, Question? question = null, AskChoice? choice = null)
    {
        if (_isClosed || _dismissing || _isBusy || _canvas.IsDragging || _textEntry is not null || _framePanel is not null || (_ask is not null && question is null)) return;
        if (!_canvas.Scene.Crop.HasArea && action != EditorAction.Color) return;
        CloseAskMenu();
        Pending = ProcessAsync(action, flattened, question, choice);
    }

    private async Task ProcessAsync(EditorAction action, Clip? flattened, Question? question, AskChoice? choice)
    {
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _action = operation;
        var token = operation.Token;
        var scene = _canvas.Scene;
        PageRender? activePage = null;
        Border? activity = null;
        TextBlock? label = null;
        var percent = -1;
        using var progress = PageRender.NeedsBands(scene.Crop.Width, scene.Crop.Height) && flattened is null
            ? DispatcherTimer.Run(Update, TimeSpan.FromMilliseconds(230)) : null;
        _isBusy = true;
        _canvas.IsBlocked = true;
        _bar.IsEnabled = _palette.IsEnabled = false;
        if (_ask is not null) _ask.IsEnabled = false;
        try
        {
            // A long capture can take seconds to flatten. Bind the destination to the user's click.
            var origin = action == EditorAction.Ask && question is null ? choice?.Origin ?? CaptureDestination() : null;
            string? color = null;
            if (action == EditorAction.Color)
            {
                var sample = _canvas.ColorAt(_canvas.Hover);
                color = _settings.ColorFormat == CopyColor.Hex ? Pixels.Hex(sample) : Pixels.Rgb(sample);
            }
            else if (action == EditorAction.Style)
            {
                using var snapshot = _canvas.Snapshot();
                var page = activePage = new PageRender(snapshot, scene, default);
                var thumb = await Task.Run(() =>
                {
                    if (page.UseBands) return page.Preview(1280, token);
                    using var result = Renderer.Flatten(snapshot, scene);
                    return Pixels.Shrink(result, 1280);
                }, token);
                if (_isClosed || token.IsCancellationRequested) { thumb.Dispose(); return; }
                try { ShowFrame(thumb, scene.Crop); }
                catch { thumb.Dispose(); throw; }
                return;
            }
            else if (action == EditorAction.Scroll)
            {
                using var snapshot = _canvas.Snapshot();
                // Only unmarked pixels enter registration. The receiving session
                // borrows this surface until the handoff returns and retains a view.
                using var initial = await Task.Run(() => CaptureSurface.Sample(snapshot, scene.Crop, token), token);
                var start = new EditorResult(action, null, scene.Crop, Scroll: new(scene, _style), Sample: initial);
                if (await _deliver(this, start, token) && !_isClosed) Dismiss();
                return;
            }
            else if (flattened is null)
            {
                var style = _style;
                using var snapshot = _canvas.Snapshot();
                var page = activePage = new PageRender(snapshot, scene, style);
                if (page.UseBands && action is EditorAction.Save or EditorAction.SaveAs)
                {
                    if (await _deliver(this, new(action, null, scene.Crop, Export: page), token) && !_isClosed) Dismiss();
                    return;
                }
                flattened = await Task.Run(() =>
                {
                    if (page.UseBands) return Core.Clip.FromPage(page, token);
                    var plain = style.Enabled && style.Backdrop == Backdrop.Transparent &&
                        style.EffectivePadding(scene.Crop.Width, scene.Crop.Height) == 0;
                    var radius = plain ? style.EffectiveRadius(scene.Crop.Width, scene.Crop.Height) : 0;
                    using var result = Renderer.Flatten(snapshot, scene, radius);
                    if (plain || !style.Enabled) return Core.Clip.Picture(result);
                    using var card = style.Render(result);
                    return Core.Clip.Picture(card);
                }, token);
            }
            token.ThrowIfCancellationRequested();
            if (action == EditorAction.Ask && question is null && flattened is not null)
            {
                if (choice is null or { Recipe: Recipe.Custom })
                {
                    await ShowAskAsync(flattened, choice is not null, origin, token);
                    return;
                }
                var prompt = Prompts.Compose(choice.Recipe, _settings, flattened.Width, flattened.Height);
                var extra = Prompts.Extra(_settings, flattened.Width, flattened.Height);
                question = new Question(Prompts.WithExtra(prompt, extra), choice.Target, choice.IsDraft,
                    choice.Assistant.Id, choice.Assistant.Vision) { Origin = origin };
            }
            if (await _deliver(this, new EditorResult(action, flattened, scene.Crop, question, color), token) && !_isClosed) Dismiss();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (UserNotice notice) { Notice(notice.Message); }
        catch (IOException) when (activePage is { UseBands: true })
        {
            Notice(Of("请检查保存目录及可用磁盘空间，长图仍可编辑。", "Check the folder and free disk space. Your page is still editable."));
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Notice(Of("操作失败。请检查剪贴板、保存目录或助手设置，图片仍可编辑。", "Action failed. Check clipboard, output folder or assistant settings. Your edits are intact."));
        }
        finally
        {
            _action = null;
            _isBusy = false;
            if (activity is not null && !_isClosed)
            {
                var outgoing = activity;
                _k.Motion.Exit(outgoing, () => _layers.Children.Remove(outgoing), scale: .992, y: -2, duration: 95);
            }
            if (!_isClosed && !_dismissing)
            {
                _canvas.IsBlocked = _ask is not null || _framePanel is not null;
                _bar.IsEnabled = _palette.IsEnabled = true;
                if (_ask is not null) _ask.IsEnabled = true;
                RefreshTools();
            }
        }

        // Poll a single atomic value, not one UI event per exported band. No HUD
        // for quick actions or while the user is choosing a Save As destination.
        bool Update()
        {
            if (_isClosed || token.IsCancellationRequested || _dismissing) return false;
            if (activePage is null || activePage.Progress < 0) return true;
            var done = activePage.Progress;
            if (done == percent) return true;
            if (activity is null)
            {
                label = _k.Text("", 12, _k.Ink, FontWeight.SemiBold).Named("PageWorkLabel");
                label.MinWidth = 112;
                var cancel = _k.Button(Glyph.X, null, Of("中止处理并保留长图  Esc", "Cancel and keep the page  Esc"),
                    () => _action?.Cancel(), height: 25, iconSize: 14).Named("CancelPageWork");
                activity = _k.Card(Row(8, _k.ScrollGlyph(19, _k.Accent), label, cancel), 14, 7, _k.Paper, true).Named("PageWork");
                activity.HorizontalAlignment = HorizontalAlignment.Center;
                activity.VerticalAlignment = VerticalAlignment.Top;
                activity.Margin = new Thickness(0, 69, 0, 0);
                _layers.Children.Insert(_layers.Children.Count - 1, activity);
                _k.Motion.Enter(activity, y: -3, duration: 143);
            }
            percent = done;
            label!.Text = done == 100 ? Of("正在收尾…", "Finishing…") : Of($"处理长图 · {done}%", $"Rendering · {done}%");
            return true;
        }
    }

    private void Notice(string message)
    {
        if (_isClosed) return;
        _status.Child = _k.Card(_k.Text(message, 13, _k.Danger, FontWeight.Medium, true), 10, 10, _k.Warm, true);
        _status.Margin = new Thickness(12, 68, 12, 0);
        _status.MaxWidth = 440;
        _status.IsVisible = true;
        _k.Motion.Enter(_status, y: -4, duration: 150);
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void Cancel()
    {
        if (!_isBusy && !_isClosed) Dismiss();
    }

    private void Dismiss()
    {
        if (_isClosed || _closing || _dismissing) return;
        _dismissing = true;
        CloseAskMenu();
        _canvas.IsBlocked = true;
        _layers.IsHitTestVisible = false;
        _statusTimer.Stop();
        // Keep the capture at exact desktop bounds until native close. Only its
        // chrome and shade recede. A detached editor can animate as a unit.
        if (_desktop.HasValue)
        {
            _canvas.Shade(false);
            _k.Motion.Present(_hints, false);
            _k.Motion.Present(_status, false);
            if (_ask is not null) _k.Motion.Present(_ask, false, y: 0, scale: 1);
        }
        _k.Motion.Exit(_desktop.HasValue ? _floating : _layers,
            () => { if (!_closing && !_isClosed) Close(); }, scale: _desktop.HasValue ? 1 : .992, y: 3, duration: 99);
    }

    public enum CommandKey { Capture, Pin, Ask, Scroll }
}

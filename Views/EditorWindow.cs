using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal enum EditorAction { Copy, Pin, Save, SaveAs, Ask, Color, Scroll, Style }
internal sealed record EditorResult(EditorAction Action, Clip? Image, Box Selection, Question? Question = null, string? Color = null);

internal sealed partial class EditorWindow : Window
{
    public Task Pending { get; private set; } = Task.CompletedTask;
    public Box Selection => _canvas.Scene.Crop;
    public PixelRect? DesktopBounds => _desktop;
    public Box SourceSize => _canvas.Document.Image;
    public event Action<CaptureMode>? SwitchRequested;
    public event Action<bool>? TextInputModeChanged;

    private readonly FrameletSettings _settings;
    private readonly Kit _k;
    private readonly PixelCanvas _canvas;
    private readonly Panel _layers;
    private readonly Canvas _floating = new();
    private readonly PixelRect? _desktop;
    private readonly Size _displaySize;
    private bool _isPlacing, _isPlacementQueued, _isTyping;
    private readonly Func<EditorWindow, EditorResult, CancellationToken, Task<bool>> _deliver;
    private readonly Func<AssistantLabel> _assistant;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Border _status = new() { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly bool _askFirst;
    private readonly bool _scrollFirst;
    private readonly bool _isNewCapture;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private QuestionPanel? _ask;
    private FramePanel? _framePanel;
    private FrameStyle _style;
    private Border? _textEditor;
    private TextBox? _textEntry;
    private SKPoint _textOrigin;
    private int _textIndex;
    private bool _isBusy, _isClosed, _hasCompleted, _isCancelling, _isChromeHidden;

    public EditorWindow(SKBitmap source, FrameletSettings settings, Func<AssistantLabel> assistant,
        Func<EditorWindow, EditorResult, CancellationToken, Task<bool>> deliver, PixelRect? desktop = null,
        Box? hint = null, bool askFirst = false, bool scrollFirst = false, bool isNewCapture = false, double scaling = 1)
    {
        _k = Kit.For(settings);
        _settings = settings;
        _assistant = assistant;
        _deliver = deliver;
        _desktop = desktop;
        _askFirst = askFirst;
        _scrollFirst = scrollFirst;
        _isNewCapture = isNewCapture;
        var frozen = desktop is not null;
        _canvas = new PixelCanvas(source, settings, frozen) { WindowHint = hint }.Named("Canvas");
        Title = Of("帧贴 · 编辑截图", "Framelet · Edit image");
        RequestedThemeVariant = _k.Theme;
        Background = _k.Ground;
        Width = 1080;
        Height = 720;
        MinWidth = 460;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (desktop is { } bounds)
        {
            WindowDecorations = WindowDecorations.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = bounds.Position;
            MinWidth = MinHeight = 1;
            _displaySize = new Size(bounds.Width / scaling, bounds.Height / scaling);
            Width = _displaySize.Width;
            Height = _displaySize.Height;
            CanResize = false;
            ShowInTaskbar = false;
            Topmost = true;
        }
        _toolLayout = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), RowDefinitions = new RowDefinitions("Auto"), RowSpacing = 5 };
        _actions = Row(2);
        _undo = _k.Button(Glyph.ArrowBackUp, null, Of("撤销  ⌘ / Ctrl + Z", "Undo  ⌘ / Ctrl + Z"), () => _canvas.Undo(), height: 32).Named("Undo");
        _redo = _k.Button(Glyph.ArrowForwardUp, null, Of("重做  ⌘ / Ctrl + Shift + Z", "Redo  ⌘ / Ctrl + Shift + Z"), () => _canvas.Undo(true), height: 32).Named("Redo");
        _zoom = _k.Text("", 11.5, _k.Muted, FontWeight.Medium);
        _style = FrameStyle.From(settings) with { Enabled = isNewCapture && settings.HasFrame };
        _decorate = _k.Button(Glyph.Polaroid, null, Of("美化截图  G", "Frame your capture  G"), () => Submit(EditorAction.Style), height: 32).Named("Style");
        _bar = Tools();
        _size = _k.Text("", 12, _k.Ink, FontWeight.Medium);
        _fill = _k.Button(Glyph.Paint, null, Of("切换填充或文字描边", "Toggle fill or text outline"), FillOrOutline, height: 26, iconSize: 15).Named("Fill");
        _hex = _k.Input("#RRGGBB").Named("Hex");
        _palette = Palette();
        var title = Row(6, Brand.Mark(24), _k.Text(Of("帧贴", "Framelet"), 13, _k.Ink, FontWeight.SemiBold), _k.Divider(true));
        var top = Row(3, title, _k.Button(Glyph.ZoomOut, null, Of("缩小", "Zoom out"), () => _canvas.Zoom(.8), height: 28, iconSize: 16),
            _zoom, _k.Button(Glyph.ZoomIn, null, Of("放大", "Zoom in"), () => _canvas.Zoom(1.25), height: 28, iconSize: 16),
            _k.Button(Glyph.Maximize, null, Of("适应窗口  0", "Fit  0"), _canvas.ResetZoom, height: 28, iconSize: 16));
        if (frozen)
        {
            top.Children.AddRange([_k.Divider(true),
                _k.Button(Glyph.DeviceDesktop, null, Of("整屏  ⌘ / Ctrl + A", "Whole display  ⌘ / Ctrl + A"), SelectAll, height: 28).Named("Full"),
                _k.Button(Glyph.LayoutNavbar, null, Of("切换至窗口选择  W", "Switch to window picker  W"), () => Switch(CaptureMode.Window), height: 28).Named("Window"),
                _k.Button(Glyph.Scan, null, Of("切换至控件选择  D", "Switch to element picker  D"), () => Switch(CaptureMode.Element), height: 28).Named("Element")]);
        }
        top.Children.Add(_k.Divider(true));
        top.Children.Add(_k.Button(Glyph.X, null, Of("取消  Esc", "Cancel  Esc"), Cancel, height: 28).Named("Cancel"));
        _top = _k.Card(top, 12, 5, shadow: true).Named("Header");
        _top.HorizontalAlignment = HorizontalAlignment.Left;
        _top.VerticalAlignment = VerticalAlignment.Top;
        _top.Margin = new Thickness(14);
        _hints = _k.Card(Row(9, _k.Icon(_askFirst ? Glyph.Sparkles : Glyph.Crop, 17, _k.Accent),
            _k.Text(_askFirst ? Of("框选后提问", "Select an area to ask about") : _scrollFirst ? Of("框选滚动区域", "Select a scrolling area") :
                Of("拖动框选", "Drag to capture"), 13, _k.Ink, FontWeight.SemiBold),
            _k.Divider(true), _k.Keycap("C"), _k.Text(Of("取色", "Color"), 12, _k.Muted), _k.Keycap("Esc"), _k.Text(Of("取消", "Cancel"), 12, _k.Muted)), 12, 9, shadow: true);
        _hints.HorizontalAlignment = HorizontalAlignment.Center;
        _hints.VerticalAlignment = VerticalAlignment.Bottom;
        _hints.Margin = new Thickness(8, 16);
        _floating.Children.AddRange([_bar, _palette]);
        _layers = new Panel { ClipToBounds = true, Children = { _canvas, _top, _hints, _floating, _status } };
        Content = _layers.Named("Editor");
        _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); _status.IsVisible = false; };
        _canvas.Changed += RefreshTools;
        _canvas.ColorSampled += color => { InkChange(_canvas.Ink with { Color = color }); Choose(Tool.Pen); };
        _canvas.SelectionCompleted += Selected;
        _canvas.SizeStep += Adjust;
        _canvas.TextRequested += StartText;
        _canvas.CancelRequested += Cancel;
        _canvas.CopyRequested += () => Submit(EditorAction.Copy);
        AddHandler(KeyDownEvent, KeyDownEditor, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, (_, e) => { if (e.Source is TextBox) SetInputLayer(true); }, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, (_, e) =>
        {
            if (e.Source is TextBox && _ask is null && _textEntry is null) SetInputLayer(false);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyUpEvent, (_, e) => { if (e.Key == Key.Space) _canvas.IsPanning = false; }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => _canvas.IsPanning = false;
        Opened += (_, _) =>
        {
            if (frozen)
            {
                CoverDisplay();
                PositionChanged += (_, _) => QueuePlacement();
                Resized += (_, _) => QueuePlacement();
                QueuePlacement();
            }
            _canvas.Focus();
            RefreshTools();
            if (!frozen && (_askFirst || _isNewCapture)) Dispatcher.UIThread.Post(Selected);
        };
        SizeChanged += (_, _) => Reposition();
        Closed += (_, _) =>
        {
            _isClosed = true;
            _lifetime.Cancel();
            _statusTimer.Stop();
            _ask?.Dispose();
            _framePanel?.Dispose();
            _canvas.Dispose();
            _lifetime.Dispose();
        };
        RefreshTools();
    }

    // Initial layout is clamped to MaxAutoSizeHint (the work area on macOS). Reassert
    // the full display on the native peer after opening, before the first paint. A
    // system full-screen transition would animate and create a new macOS Space.
    private void CoverDisplay()
    {
        if (_desktop is not { } bounds || !IsVisible || _isClosed || PlatformImpl is not { } peer) return;
        _isPlacing = true;
        try
        {
            if (Math.Abs(peer.ClientSize.Width - _displaySize.Width) > .01 || Math.Abs(peer.ClientSize.Height - _displaySize.Height) > .01)
                peer.Resize(_displaySize, WindowResizeReason.Application);
            if (Position != bounds.Position) Position = bounds.Position;
        }
        finally { _isPlacing = false; }
    }

    private void QueuePlacement()
    {
        if (_isPlacing || _isPlacementQueued || _isClosed || !IsVisible) return;
        _isPlacementQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            try { CoverDisplay(); }
            finally { _isPlacementQueued = false; }
        }, DispatcherPriority.Loaded);
    }

    private void Switch(CaptureMode mode)
    {
        if (_isBusy || _isClosed || _canvas.Document.Current.Marks.Length > 0)
        {
            Notice(Of("请先保存或清除已有标注。", "Save or clear the annotations first."));
            return;
        }
        SwitchRequested?.Invoke(mode);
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
        if (_askFirst) Ask();
        else if (_scrollFirst) StartScroll();
        else if (_isNewCapture)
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
        if (_isClosed || _isBusy || _textEntry is not null || _ask is not null || _framePanel is not null) return;
        if (!_canvas.Scene.Crop.HasArea)
        {
            if (key == CommandKey.Capture) SelectAll();
            else Notice(Of("请先拖动框选。", "Select an area first."));
            return;
        }
        if (key == CommandKey.Ask) Ask();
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
        QueuePlacement();
    }

    private void KeyDownEditor(object? sender, KeyEventArgs e)
    {
        if (_isClosed || e.Handled || IsComposing(FocusManager?.GetFocusedElement() as TextBox)) return;
        var key = e.Key;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var primary = (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0;
        if (key == Key.Escape)
        {
            if (_isBusy) { if (!_isCancelling) { _isCancelling = true; _lifetime.Cancel(); } }
            else if (_canvas.IsDragging) { _canvas.AbortGesture(); RefreshTools(); }
            else if (_ask is not null) EndAsk();
            else if (_framePanel is not null) EndFrame();
            else if (_textEditor is not null) EndText(false);
            else if (_hex.IsFocused) _canvas.Focus();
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
            if (primary && key == Key.Enter) { _ask.Confirm(); e.Handled = true; }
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
                case Key.Delete: _canvas.ClearMarks(); break;
                default: return;
            }
        }
        else if (e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            switch (key)
            {
                case Key.Enter: Submit(EditorAction.Copy); break;
                case Key.F1: Shortcut(CommandKey.Capture); break;
                case Key.F2: Shortcut(CommandKey.Ask); break;
                case Key.F3: Shortcut(CommandKey.Pin); break;
                case Key.Space: _canvas.IsPanning = true; break;
                case Key.G: Submit(EditorAction.Style); break;
                case Key.F4: _isChromeHidden = !_isChromeHidden; RefreshTools(); break;
                case Key.C: Submit(EditorAction.Color); break;
                case Key.W when _desktop is not null: Switch(CaptureMode.Window); break;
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
        _floating.Children.Add(_textEditor);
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
        _floating.Children.Remove(_textEditor);
        _textEntry = null;
        _textEditor = null;
        SetInputLayer(false);
        _canvas.IsBlocked = false;
        if (accept && !string.IsNullOrWhiteSpace(value)) _canvas.SetText(_textOrigin, _textIndex, value);
        _canvas.Focus();
        RefreshTools();
    }

    private void StartScroll()
    {
        if (_canvas.Scene.Marks.Length > 0)
        {
            Notice(Of("长截图需先拼接后标注。请撤销或清除标注后重试。", "Stitch before annotating. Undo or clear your marks first."));
            return;
        }
        Submit(EditorAction.Scroll);
    }

    private void ShowFrame(SKBitmap thumb, Box crop)
    {
        _framePanel = new FramePanel(_k, thumb, crop, _style, (value, remember) =>
        {
            _style = value;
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
        _layers.Children.Remove(_framePanel);
        _framePanel.Dispose();
        _framePanel = null;
        SetInputLayer(false);
        _canvas.IsBlocked = false;
        _canvas.Focus();
        RefreshTools();
    }

    private void Ask() => Submit(EditorAction.Ask);

    private void ShowAsk(Clip clip)
    {
        _ask = new QuestionPanel(_k, _settings, clip, _assistant(), question => Submit(EditorAction.Ask, clip, question), EndAsk)
        {
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16)
        };
        SetInputLayer(true);
        _layers.Children.Insert(_layers.Children.Count - 1, _ask);
        _canvas.IsBlocked = true;
        RefreshTools();
        Dispatcher.UIThread.Post(() => _ask?.FocusInput(), DispatcherPriority.Input);
    }

    private void EndAsk()
    {
        if (_ask is null || _isBusy) return;
        _layers.Children.Remove(_ask);
        _ask.Dispose();
        _ask = null;
        SetInputLayer(false);
        _canvas.IsBlocked = false;
        _canvas.Focus();
        RefreshTools();
    }

    private void Submit(EditorAction action, Clip? flattened = null, Question? question = null)
    {
        if (_isClosed || _isBusy || _canvas.IsDragging || _textEntry is not null || _framePanel is not null || (_ask is not null && question is null)) return;
        if (!_canvas.Scene.Crop.HasArea && action != EditorAction.Color) return;
        Pending = ProcessAsync(action, flattened, question);
    }

    private async Task ProcessAsync(EditorAction action, Clip? flattened, Question? question)
    {
        var token = _lifetime.Token;
        var scene = _canvas.Scene;
        _isBusy = true;
        _canvas.IsBlocked = true;
        _bar.IsEnabled = _palette.IsEnabled = false;
        if (_ask is not null) _ask.IsEnabled = false;
        try
        {
            string? color = null;
            if (action == EditorAction.Color)
            {
                var sample = _canvas.ColorAt(_canvas.Hover);
                color = _settings.ColorFormat == CopyColor.Hex ? Pixels.Hex(sample) : Pixels.Rgb(sample);
            }
            else if (action == EditorAction.Style)
            {
                using var snapshot = _canvas.Snapshot();
                var thumb = await Task.Run(() =>
                {
                    using var result = Renderer.Flatten(snapshot, scene);
                    return Pixels.Shrink(result, 1280);
                }, token);
                if (_isClosed || token.IsCancellationRequested) { thumb.Dispose(); return; }
                try { ShowFrame(thumb, scene.Crop); }
                catch { thumb.Dispose(); throw; }
                return;
            }
            else if (flattened is null)
            {
                var style = _style;
                using var snapshot = _canvas.Snapshot();
                flattened = await Task.Run(() =>
                {
                    using var result = Renderer.Flatten(snapshot, scene);
                    if (!style.Enabled || action == EditorAction.Scroll) return Core.Clip.Picture(result);
                    using var card = style.Render(result);
                    return Core.Clip.Picture(card);
                }, token);
            }
            token.ThrowIfCancellationRequested();
            if (action == EditorAction.Ask && question is null && flattened is not null) ShowAsk(flattened);
            else if (await _deliver(this, new EditorResult(action, flattened, scene.Crop, question, color), token) && !_isClosed) Close();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (UserNotice notice) { Notice(notice.Message); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Notice(Of("操作失败。请检查剪贴板、保存目录或助手设置，图片仍可编辑。", "Action failed. Check clipboard, output folder or assistant settings. Your edits are intact."));
        }
        finally
        {
            _isBusy = false;
            if (!_isClosed)
            {
                if (_isCancelling) Close();
                else
                {
                    _canvas.IsBlocked = _ask is not null || _framePanel is not null;
                    _bar.IsEnabled = _palette.IsEnabled = true;
                    if (_ask is not null) _ask.IsEnabled = true;
                    RefreshTools();
                }
            }
        }
    }

    private void Notice(string message)
    {
        if (_isClosed) return;
        _status.Child = _k.Card(_k.Text(message, 13, _k.Danger, FontWeight.Medium, true), 10, 10, _k.Warm, true);
        _status.Margin = new Thickness(12, 68, 12, 0);
        _status.MaxWidth = 440;
        _status.IsVisible = true;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void Cancel()
    {
        if (!_isBusy && !_isClosed) Close();
    }

    public enum CommandKey { Capture, Pin, Ask }
}

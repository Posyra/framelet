using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Everywhere.Interop;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

/// <summary>Visible, user-driven scrolling. No clicks or synthetic scroll events. One capture or alignment at a time.</summary>
internal sealed partial class ScrollWindow : Window
{
    public Task<SKBitmap?> Completion => _result.Task;
    public int OriginalOffset { get; private set; }
    private readonly TaskCompletionSource<SKBitmap?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _sampling;
    private readonly ScrollJoiner _join;
    private readonly Func<CancellationToken, Task<SKBitmap>> _grab;
    private readonly Func<CancellationToken, Task<SKBitmap?>>? _choose;
    private readonly Kit _k;
    private readonly TextBlock _summary, _guide;
    private string _instruction = "", _shortGuide = "";
    private readonly Button _pause, _undo, _align, _add, _finish, _select, _cancel;
    private readonly WindowMotion _trajectory;
    private readonly Border _bar;
    private CancellationTokenSource? _assembly;
    private bool _pickOnce, _correcting, _applying, _finishAfterAdjustment, _finalSample;
    private readonly Border _dot;
    private readonly ScrollBarLayout _panel;
    private readonly PixelRect _work;
    private readonly double _density;
    private readonly ScrollCadence _cadence;
    private readonly bool _manual, _adaptive;
    private bool _showPreview;
    private readonly PixelRect? _selection;
    private readonly Region? _region;
    private Box _obstruction, _pendingObstruction;
    private bool _excluded, _atBottom;
    private ScrollDock _dock;
    private readonly Button _previewButton, _toggle, _collapse;
    private readonly TextBlock _done;
    private readonly ScrollPreview _preview;
    private readonly StackPanel _actions;
    private bool _started;
    private bool _isPaused, _isFinishing, _isClosed, _busy, _step;
    private bool? _lastPause;
    private int? _adjustment;
    private int _misses;
    private JoinState? _candidate, _notice;
    private int _observations;
    private Action? _afterSample;
    private SKBitmap? _pending;
    private ScrollReview? _review;
    private Task _worker = Task.CompletedTask;

    public ScrollWindow(SKBitmap first, Region? region, FrameletSettings settings, IWindowHelper helper,
        Func<CancellationToken, Task<SKBitmap>> grab, double scaling, CancellationToken token,
        Func<CancellationToken, Task<SKBitmap?>>? choose = null)
    {
        _sampling = CancellationTokenSource.CreateLinkedTokenSource(token);
        _join = new ScrollJoiner(first, settings.FillScrollSides);
        _adaptive = settings.AdaptiveScroll;
        _showPreview = settings.ShowScrollPreview;
        _grab = grab;
        _choose = choose;
        _manual = !region.HasValue;
        _isPaused = _manual;
        _cadence = new ScrollCadence(settings.ScrollInterval, _adaptive && !_manual);
        _k = Kit.For(settings);
        _trajectory = new WindowMotion(this, _k.Motion);
        RequestedThemeVariant = _k.Theme;
        Title = Of("帧贴 · 滚动长截图", "Framelet · Scrolling capture");
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        _region = region;
        _selection = region?.ScreenSelection;
        var placement = FloatingPlacement.Choose(Screens, FloatingPosition.Display, null, region?.ScreenSelection);
        _work = placement.Work;
        _density = region.HasValue ? scaling : placement.Density;
        _dock = ScrollDock.Choose(_work, _selection, _density, _showPreview);
        Position = _dock.Position;
        Width = _dock.Width;
        Height = _dock.Height;
        _summary = _k.Text("", 13.5, _k.Ink, FontWeight.SemiBold).Named("ScrollSummary");
        _guide = _k.Text("", 11, _k.Muted).Named("ScrollGuide");
        _pause = _k.Button(Glyph.PlayerPause, null, Of("暂停或继续", "Pause or resume"), TogglePause, Tone.Accent, 29, 16).Named("PauseScroll");
        _pause.IsVisible = !_manual;
        _add = _k.Button(Glyph.CameraPlus, null, Of("手动采集下一帧", "Capture the next frame"), () => _step = true, Tone.Accent, 27, 15).Named("ScrollNext");
        _select = _k.Button(Glyph.Crop, null, Of("使用系统选区接一帧", "Pick the next frame manually"),
            () => { _pickOnce = true; _step = true; }, Tone.Soft, 27, 15).Named("PickScroll");
        _select.IsVisible = false;
        _add.IsVisible = _manual;
        _undo = _k.Button(Glyph.ArrowBackUp, null, Of("撤回上次拼接", "Undo last join"), Undo, height: 27, iconSize: 15).Named("UndoScroll");
        _align = _k.Button(Glyph.AdjustmentsHorizontal, null, Of("手动调整接缝", "Align manually"), Review, height: 27, iconSize: 15).Named("ReviewScroll");
        _done = _k.Text(Of("完成", "Done"), 12, _k.OnSolid, FontWeight.SemiBold);
        var done = Row(4, _k.Icon(Glyph.Check, 16, _k.OnSolid), _done);
        done.HorizontalAlignment = HorizontalAlignment.Center;
        _finish = _k.Surface(done, Of("编辑长截图  F1", "Edit stitched image  F1"), () => Stop(true), Tone.Solid).Named("FinishScroll");
        _finish.Height = 30;
        _cancel = _k.Button(Glyph.X, null, Of("取消", "Discard"), () => Stop(false), height: 27, iconSize: 15).Named("CancelScroll");
        _dot = new Border { Background = _k.Solid, Width = 6, Height = 6, CornerRadius = new CornerRadius(3) }.Center().Named("ScrollIndicator");
        _preview = new ScrollPreview(_k) { IsHitTestVisible = false }.Named("ScrollPreview");
        var expand = Of("展开或收起实时预览", "Expand or collapse live preview");
        _previewButton = _k.Surface(_preview, expand, TogglePreview, Tone.Soft).Named("ToggleScrollPreview");
        _previewButton.CornerRadius = new CornerRadius(10);
        _previewButton.ClipToBounds = true;
        _previewButton.VerticalContentAlignment = VerticalAlignment.Stretch;
        _previewButton.VerticalAlignment = VerticalAlignment.Stretch;
        _toggle = _k.Button(null, null, expand, TogglePreview, Tone.Accent, 34, symbol: _k.ScrollGlyph(21, _k.Accent)).Named("ScrollGlyph");
        _toggle.CornerRadius = new CornerRadius(11);
        _collapse = _k.Button(Glyph.ArrowsDiagonalMinimize, null, Of("收起预览", "Collapse preview"), TogglePreview,
            Tone.Plain, 27, 15).Named("CollapseScroll");
        // A transition can move the button away from the pointer between press
        // and release. Commit only reversible view changes on press.
        _previewButton.ClickMode = _toggle.ClickMode = _collapse.ClickMode = ClickMode.Press;
        var dimensions = new Viewbox
        {
            Child = _summary, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = 19
        };
        var info = Col(2, dimensions, Columns("Auto,*", 5, _dot, _guide)).Named("ScrollGrip");
        info.VerticalAlignment = VerticalAlignment.Center;
        var heading = Columns("Auto,*,Auto", 0, _toggle, info, _collapse);
        _toggle.Margin = new Thickness(0, 0, 9, 0);
        _actions = Row(4, _pause, _add, _select, _undo, _align, _k.Divider(true), _cancel, _finish);
        _actions.HorizontalAlignment = HorizontalAlignment.Center;
        _actions.VerticalAlignment = VerticalAlignment.Center;
        _panel = new ScrollBarLayout(heading, _actions, _previewButton);
        _bar = _k.Card(_panel, 17, 8, Kit.Wash(_k.Paper, _k.Glass)).Named("ScrollStatus");
        _add.PropertyChanged += StepVisibilityChanged;
        _select.PropertyChanged += StepVisibilityChanged;
        WireGrip(info);
        WireHints(info);
        LayoutDock(_dock);
        if (_showPreview) RefreshPreview();
        _bar.ClipToBounds = true;
        Content = _bar;
        KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            if (_review is not null) SkipReview();
            else Stop(false);
            args.Handled = true;
        };
        State(_manual ? NextFrame() : Progress(), _manual ? Of("手动采集", "Manual") : Of("开始滚动", "Start scrolling"));
        _k.Motion.Enter(_bar, y: 5, scale: .985, duration: 155);
        Opened += (_, _) =>
        {
            if (_started) return;
            _started = true;
            helper.SetWindowProperties(this, WindowInputMode.NonActivating, layer: WindowLayer.Overlay);
            _excluded = ScrollCapture.Exclude(this);
            _worker = SampleAsync();
        };
        Closed += (_, _) =>
        {
            _isClosed = true;
            _hintDelay?.Dispose();
            if (!_sampling.IsCancellationRequested) _sampling.Cancel();
        };
    }

    private void LayoutDock(ScrollDock size)
    {
        var expanded = size.Expanded;
        var tiny = _showPreview && !expanded;
        _panel.Review = _review is not null;
        _previewButton.IsVisible = _showPreview;
        _preview.Margin = new Thickness(tiny ? 2 : 4);
        _toggle.IsVisible = !tiny;
        _collapse.IsVisible = expanded;
        SizeActions(size);
        ShowGuide(size.Expanded);
    }

    private void StepVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (!_isClosed && e.Property == IsVisibleProperty) SizeActions(_dock);
    }

    private void SizeActions(ScrollDock size)
    {
        // An outgoing step button still occupies its slot until its exit completes.
        var tools = !_manual && (_isPaused || _add.IsVisible || _select.IsVisible);
        _done.IsVisible = size.Expanded ? size.Width >= 220 && (!tools || _choose is null) : size.Width >= 380 && !tools;
        _finish.Width = _done.IsVisible ? 66 : 34;
        _actions.Spacing = size.Expanded && !tools ? 5 : 3;
    }

    private void TogglePreview()
    {
        if (_review is not null || _isFinishing || _sampling.IsCancellationRequested) return;
        if (_busy) { _afterSample = TogglePreview; return; }
        ClearHint();
        var next = ScrollDock.Choose(_work, _selection, _density, !_dock.Expanded, forced: true, atBottom: _atBottom);
        if (_placed) next = next.Beside(_dock, _work, _selection, _density);
        if (!_showPreview) { _showPreview = true; RefreshPreview(); }
        _dock = next;
        LayoutDock(_dock);
        _trajectory.To(next.Width, next.Height, next.Position, 216);
    }

    private void RefreshPreview()
    {
        if (!_showPreview) return;
        using var thumb = _join.Preview();
        DisplayPreview(thumb);
    }

    private void DisplayPreview(ScrollSnapshot thumb)
    {
        _preview.Update(thumb, _join.Count, _join.LastShift, _join.Height);
        AutomationProperties.SetName(_previewButton, Of($"长截图预览，{_join.Width} × {_join.Height} 像素，点击切换大小",
            $"Live preview, {_join.Width} × {_join.Height} pixels. Click to resize"));
    }

    public void Stop(bool keep)
    {
        if (_isClosed || _sampling.IsCancellationRequested) return;
        if (_assembly is not null)
        {
            if (!keep) _assembly.Cancel();
            return;
        }
        if (keep && (_isFinishing || _review is not null)) return;
        if (keep && (_adjustment is not null || _applying)) { _finishAfterAdjustment = true; return; }
        if (keep && _started && !_isPaused && !_manual && _review is null)
        {
            // F1 can land between the final wheel tick and the next scheduled sample.
            // Let the single reader finish once, even if it is currently matching a pair.
            if (_finalSample) return;
            _finalSample = _step = true;
            _afterSample = null;
            _bar.IsHitTestVisible = false;
            ClearHint();
            if (!_busy) State(Of("正在收尾…", "Finishing…"));
            return;
        }
        EndSampling(keep);
    }

    private void EndSampling(bool keep)
    {
        if (_isClosed || _sampling.IsCancellationRequested) return;
        _isFinishing = keep;
        ClearHint();
        _afterSample = null;
        if (!keep) _sampling.Cancel();
    }

    // Leave the dock mounted while the page is being assembled. A short operation
    // needs no intermediate flash. Longer ones can be interrupted and retried,
    // keeping the original strips, the selected area and the last adjustable seam.
    private async Task<SKBitmap?> AssembleAsync(CancellationToken token)
    {
        _finalSample = _finishAfterAdjustment = _step = _pickOnce = false;
        _bar.IsHitTestVisible = true;
        _summary.Text = $"{_join.Width} × {_join.Height}";
        _assembly = CancellationTokenSource.CreateLinkedTokenSource(token);
        var cancellation = _assembly.Token;
        var progress = 0;
        var shown = false;
        var last = -1;
        using var timer = DispatcherTimer.Run(() =>
        {
            if (_isClosed || cancellation.IsCancellationRequested) return false;
            if (!shown)
            {
                shown = true;
                _pause.IsEnabled = _add.IsEnabled = _select.IsEnabled = _undo.IsEnabled = _align.IsEnabled = _finish.IsEnabled = false;
                var label = Of("中止合成，保留长图", "Stop assembly and keep the capture");
                AutomationProperties.SetName(_cancel, label);
            }
            var value = Volatile.Read(ref progress);
            if (last != value)
            {
                last = value;
                _guide.Text = Of($"合成长图 · {value}%", $"Assembling · {value}%");
            }
            return true;
        }, TimeSpan.FromMilliseconds(155));
        try
        {
            var result = await Task.Run(() => _join.Finish(cancellation, value => Volatile.Write(ref progress, value)), cancellation);
            if (!cancellation.IsCancellationRequested) return result;
            result.Dispose();
            cancellation.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!token.IsCancellationRequested) PauseForRetry(Of("合成已停止 · 进度已保留", "Assembly stopped · Progress retained"), Of("已保留", "Kept"));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            if (!token.IsCancellationRequested) PauseForRetry(Of("请检查可用空间后重试", "Check storage and try again"), Of("检查磁盘空间", "Check storage"));
        }
        finally
        {
            _assembly.Dispose();
            _assembly = null;
            _isFinishing = false;
        }
        return null;

        void PauseForRetry(string message, string brief)
        {
            _isPaused = true;
            _isFinishing = false;
            var discard = Of("取消", "Discard");
            AutomationProperties.SetName(_cancel, discard);
            State(message, brief);
        }
    }

    private static string NextFrame() => Of("滚动后点相机续接", "Scroll, then capture");

    private void TogglePause()
    {
        if (_manual || _review is not null || _isFinishing) return;
        _isPaused = !_isPaused;
        _candidate = _notice = null;
        _misses = 0;
        _step = _pickOnce = false;
        if (_isPaused) State(Of("暂停 · 可单次采集", "Paused · Step or resume"), Of("已暂停", "Paused"));
        else Tracking();
    }

    private void ShowGuide(bool expanded)
    {
        var text = _hoverHint ?? (expanded || _review is not null ? _instruction : _shortGuide);
        if (_guide.Text != text) _guide.Text = text;
    }

    private void State(string text, string? compact = null)
    {
        var summary = $"{_join.Width} × {_join.Height}";
        if (_summary.Text != summary) _summary.Text = summary;
        _dot.Background = _isPaused || _misses >= 3 ? _k.Peach.Solid : _k.Solid;
        _shortGuide = compact ?? text;
        if (_instruction != text)
        {
            _instruction = text;
            AutomationProperties.SetName(_guide, text);
        }
        ShowGuide(_dock.Expanded);
        if (_lastPause != _isPaused)
        {
            SizeActions(_dock);
            _pause.Content = _k.Icon(_isPaused ? Glyph.PlayerPlay : Glyph.PlayerPause, 16, _k.Accent);
            if (IsVisible && _pause.Content is Control icon) _k.Motion.Enter(icon, y: 0, scale: .83, duration: 134);
            _lastPause = _isPaused;
        }
        EnableActions();
    }

    private void EnableActions()
    {
        if (_isClosed || _sampling.IsCancellationRequested || _isFinishing) return;
        var idle = !_busy && _review is null && _adjustment is null;
        _pause.IsEnabled = _review is null && _adjustment is null;
        var step = _isPaused && _review is null;
        _k.Motion.Present(_add, step, y: 2, scale: .97, duration: 120);
        _k.Motion.Present(_select, step && !_manual && _choose is not null, y: 2, scale: .97, duration: 126);
        _add.IsEnabled = _select.IsEnabled = idle && step;
        // An automatic sample may take multiple display frames. Leave these controls
        // stable and queue a click until the worker returns ownership of the joiner.
        if (idle || _review is not null || _adjustment is not null)
        {
            _undo.IsEnabled = idle && _join.CanUndo;
            _align.IsEnabled = idle && (_pending is not null || _join.CanUndo);
        }
        if (idle) AutomationProperties.SetName(_align, _pending is not null ? Of("手动对齐本帧", "Align this frame") :
            Of("查看并调整上一道接缝", "Review the last seam"));
        _finish.IsEnabled = _review is null && _adjustment is null && !_applying;
    }

    private void Undo()
    {
        if (_isFinishing) return;
        if (_busy) { _afterSample = Undo; return; }
        if (_review is not null || !_join.Undo()) return;
        _isPaused = true;
        _pending?.Dispose();
        _pending = null;
        RefreshPreview();
        State(Of("已撤回 · 返回上一位置后继续", "Undone · Go back and resume"), Of("已撤回", "Undone"));
    }

    private void Review()
    {
        if (_isFinishing) return;
        if (_busy) { _afterSample = Review; return; }
        if (_review is not null || _adjustment is not null || _pending is null && !_join.CanUndo) return;
        _isPaused = true;
        _step = _pickOnce = false;
        _correcting = _pending is null;
        _trajectory.Complete();
        _k.Motion.ClearOutgoing(_panel);
        _review = new ScrollReview(_k, _join, _pending, delta =>
        {
            _adjustment = delta;
            EndReview();
        }, SkipReview);
        _panel.Children.Add(_review);
        var large = ScrollDock.Choose(_work, _selection, _density, false, review: true);
        if (_placed) large = large.Beside(_dock, _work, _selection, _density);
        LayoutDock(large);
        _trajectory.To(large.Width, large.Height, large.Position, 203);
        State(_correcting ? Of("微调上一处拼接 · 两侧绿线应对齐", "Last seam · Check the mint markers") :
            Of("绿色标记指示接缝，两边应连续", "Align both sides of the mint seam markers"));
        _k.Motion.Enter(_review, y: 5, duration: 165);
    }

    private void SkipReview()
    {
        _pending?.Dispose();
        _pending = null;
        _correcting = false;
        EndReview();
    }

    private void EndReview()
    {
        if (_review is null) return;
        _k.Motion.Retire(_panel, _review, _review.Dispose);
        _review = null;
        LayoutDock(_dock);
        _trajectory.To(_dock.Width, _dock.Height, _dock.Position, 176);
        State(_manual ? NextFrame() : Of("已暂停 · 点击继续", "Paused · Click to resume"), Of("已暂停", "Paused"));
    }

    private async Task<SKBitmap?> ReadAsync(CancellationToken token)
    {
        var pick = _manual || _pickOnce;
        _pickOnce = false;
        _obstruction = default;
        if (pick)
        {
            // Only an explicitly requested system selection needs a clear interactive desktop.
            Hide();
            try
            {
                await Task.Delay(65, token);
                return _choose is null ? null : await _choose(token);
            }
            finally
            {
                if (!_isClosed && !_sampling.IsCancellationRequested)
                {
                    Show();
                    _excluded = ScrollCapture.Exclude(this);
                }
            }
        }
        if (!_excluded && _region is { } region)
        {
            var footprint = new PixelRect(Position, PixelSize.FromSize(ClientSize, _density));
            var bleed = (int)Math.Ceiling(8 * _density);
            var panel = new PixelRect(footprint.X - bleed, footprint.Y - bleed, footprint.Width + 2 * bleed, footprint.Height + 2 * bleed);
            if (panel.Intersects(region.ScreenSelection))
            {
                var number = ScrollCapture.WindowNumber(this);
                if (number != 0 && await Task.Run(() => ScrollCapture.Below(region, number, token), token) is { } clean) return clean;
                var overlap = Region.ToSource(region.Desktop, region.Source, panel).Intersect(region.Selection);
                _obstruction = overlap with { X = overlap.X - region.Selection.X, Y = overlap.Y - region.Selection.Y };
            }
        }
        return await _grab(token);
    }

    private string Progress() => _join.Direction switch
    {
        < 0 => Of("向上采集 · F1 完成", "Going up · F1 to finish"),
        > 0 => Of("向下采集 · F1 完成", "Going down · F1 to finish"),
        _ => Of("在选区内滚动", "Scroll in the selection")
    };

    private void Tracking() => State(Progress(), _join.Direction switch
    {
        < 0 => Of("向上采集", "Scrolling up"),
        > 0 => Of("向下采集", "Scrolling down"),
        _ => Of("开始滚动", "Start scrolling")
    });

    // A touchpad bounce or an animated icon can alternate direction, missing
    // overlap and idle samples. Confirm the message before replacing the seam
    // candidate. A real append, a safety stop and explicit actions are immediate.
    private bool Publish(JoinState status, bool explicitAction)
    {
        _misses = status == JoinState.Uncertain ? _misses + 1 : 0;
        if (explicitAction || status is JoinState.Added or JoinState.Resized or JoinState.MovePanel)
        {
            _candidate = _notice = null;
            return true;
        }
        if (_candidate != status) { _candidate = status; _observations = 0; }
        _observations++;
        var required = status == JoinState.Uncertain ? 3 : 2;
        if (_observations < required) return false;
        if (_notice == status && status != JoinState.Uncertain) return false;
        _notice = status;
        return true;
    }

    private void PauseForLastFrame(SKBitmap? pending = null)
    {
        _finalSample = false;
        _bar.IsHitTestVisible = true;
        _isPaused = true;
        _pending?.Dispose();
        _pending = pending;
        _pendingObstruction = _obstruction;
        State(Of("末帧未接上 · 回滚后继续，或再按 F1 保留已拼接部分", "Last frame missed · Scroll back and resume, or F1 to keep joined rows"),
            Of("末帧未接上 · F1 保留已拼接部分", "Last frame missed · F1 keeps joined rows"));
    }

    private async Task SampleAsync()
    {
        var token = _sampling.Token;
        SKBitmap? assembled = null;
        var lastProgress = Environment.TickCount64;
        var due = lastProgress + _cadence.Initial;
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (_isFinishing)
                {
                    assembled = await AssembleAsync(token);
                    if (assembled is not null) break;
                    continue;
                }
                var now = Environment.TickCount64;
                if (_review is not null || _dragging || now < _settleUntil || _adjustment is null && (_trajectory.Moving || !_step && (_isPaused || now < due)))
                {
                    await Task.Delay(_isPaused ? 70 : (int)Math.Clamp(due - now, 12, 100), token);
                    continue;
                }
                var finishing = _finalSample;
                JoinState? observation = null;
                var sampleHeight = 0;
                _busy = true;
                EnableActions();
                try
                {
                    var forced = _adjustment;
                    _adjustment = null;
                    _applying = forced.HasValue;
                    var revise = _applying && _correcting;
                    _correcting = false;
                    var single = _step;
                    _step = false;
                    if (forced is null && !single && now - lastProgress > 240_000)
                    {
                        _isPaused = true;
                        lastProgress = now;
                        State(Of("长时间未滚动，已暂停。可继续或完成。", "Paused after inactivity. Resume or finish."), Of("已暂停", "Paused"));
                        continue;
                    }
                    using var timeout = finishing ? CancellationTokenSource.CreateLinkedTokenSource(token) : null;
                    timeout?.CancelAfter(800);
                    var placement = _placementRevision;
                    var received = forced.HasValue ? _pending : await ReadAsync(timeout?.Token ?? token);
                    if (forced.HasValue) { _pending = null; _obstruction = _pendingObstruction; }
                    using var next = received;
                    if (forced is null && placement != _placementRevision)
                    {
                        _step |= single;
                        finishing = false;
                        continue;
                    }
                    if (finishing && next is null && !_isClosed && !token.IsCancellationRequested)
                    {
                        PauseForLastFrame();
                        finishing = false;
                        continue;
                    }
                    if (!revise && (next is null || _isPaused && !single && forced is null)) continue;
                    token.ThrowIfCancellationRequested();
                    var show = _showPreview && !finishing;
                    var sample = await Task.Run(() =>
                    {
                        var status = revise ? _join.CorrectLast(forced!.Value, token) : _join.Append(next!, token, forced, _obstruction);
                        var preview = show && status == JoinState.Added && !token.IsCancellationRequested ? _join.Preview() : null;
                        return (status, preview);
                    }, token);
                    using var preview = sample.preview;
                    if (_isClosed || token.IsCancellationRequested) continue;
                    observation = sample.status;
                    sampleHeight = next?.Height ?? 0;
                    if (finishing)
                    {
                        // A keypress after a large jump should not silently crop away
                        // the entire last screen. Keep the previous reference for a retry.
                        if (sample.status is JoinState.Uncertain or JoinState.Obstructed or JoinState.MovePanel or JoinState.Resized)
                        {
                            PauseForLastFrame(sample.status == JoinState.Uncertain ? _join.MaskPanel(next!, _obstruction) : null);
                            finishing = false;
                        }
                        continue;
                    }
                    if (!Publish(sample.status, single || forced.HasValue || _isPaused)) continue;
                    _pending?.Dispose();
                    _pending = null;
                    switch (sample.status)
                    {
                        case JoinState.Added:
                            if (preview is not null) DisplayPreview(preview);
                            lastProgress = Environment.TickCount64;
                            if (!_isPaused) Tracking();
                            else
                            {
                                var delta = $"{(_join.Direction > 0 ? "↓" : "↑")} {Math.Abs(_join.LastShift)} px";
                                State(revise ? Of($"接缝已更新 {delta}", $"Seam updated {delta}") :
                                    _manual ? NextFrame() : Of($"已接上 {delta} · 暂停中", $"Joined {delta} · Paused"), delta);
                            }
                            break;
                        case JoinState.Unchanged when single:
                            goto case JoinState.Uncertain;
                        case JoinState.Unchanged:
                            if (!_isPaused) Tracking();
                            break;
                        case JoinState.MovePanel when forced is null && (_placed || _atBottom != (_obstruction.Center.Y < next!.Height * .5f)):
                            // An unfiltered compositor needs the panel on the trailing edge.
                            // Move it once, then resample against the same clean reference.
                            _placed = false;
                            _atBottom = _obstruction.Center.Y < next!.Height * .5f;
                            _dock = ScrollDock.Choose(_work, _selection, _density, _dock.Expanded, forced: true, atBottom: _atBottom);
                            _trajectory.To(_dock.Width, _dock.Height, _dock.Position, 195);
                            _step = single;
                            break;
                        case JoinState.MovePanel:
                        case JoinState.Obstructed:
                            State(Of("请稍回滚，或手选一帧", "Scroll back or pick a frame"), Of("请稍回滚", "Scroll back"));
                            break;
                        case JoinState.Reversed:
                            State(Of("正在回滚 · 已保留原进度", "Scrolling back · Progress retained"), Of("正在回滚", "Reversing"));
                            break;
                        case JoinState.Uncertain:
                            if (_manual || !_adaptive && _misses >= 3) _isPaused = true;
                            // A clean immutable capture can share its pixel storage with
                            // the seam inspector until a later sample replaces it.
                            _pending = !_obstruction.HasArea && next!.IsImmutable
                                ? CaptureSurface.Rows(next, 0, next.Height) : _join.MaskPanel(next!, _obstruction);
                            _pendingObstruction = _obstruction;
                            State(_isPaused ? Of("未对齐 · 点调节按钮手动拼接，或回滚后继续", "Paused · Adjust seam or scroll back and resume") :
                                Of("请稍回滚或手动对齐", "Scroll back or align"), Of("请稍回滚", "Scroll back"));
                            break;
                        case JoinState.Resized:
                            _isPaused = true;
                            State(_manual ? Of("尺寸不同，请重新选取相同区域", "Different size · Select the same area again") :
                                Of("选区已变化 · 重新采集或完成", "Area changed · Retry or finish"), Of("选区已变", "Area changed"));
                            break;
                    }
                }
                catch (Exception error) when (!token.IsCancellationRequested && error is not OutOfMemoryException)
                {
                    if (finishing)
                    {
                        if (!_isClosed) PauseForLastFrame();
                        finishing = false;
                        continue;
                    }
                    _isPaused = true;
                    State(!_manual && _choose is not null
                        ? Of("取屏失败 · 重试或用裁剪按钮手选一帧", "Capture failed · Retry or pick a frame")
                        : Of("本帧采集失败，已保留进度。点相机重试。", "Capture failed. Progress retained. Tap the camera to retry."), Of("请重试", "Retry capture"));
                }
                finally
                {
                    _busy = _applying = false;
                    if (finishing || _finishAfterAdjustment) EndSampling(true);
                    var action = _afterSample;
                    _afterSample = null;
                    if (!_isClosed && !token.IsCancellationRequested) action?.Invoke();
                    EnableActions();
                    // Catch momentum scrolling early; slow down again on an idle page.
                    // If the user overshoots, keep the last trusted reference and try
                    // to reconnect when overlap returns. Never start a second reader.
                    var delay = _cadence.Advance(observation, _join.LastShift, sampleHeight, _misses);
                    due = Math.Max(now + delay, Environment.TickCount64 + 16);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _result.TrySetException(ex); }
        try
        {
            if (!_isClosed && IsVisible && Opacity > 0)
            {
                _bar.IsHitTestVisible = false;
                var retired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _k.Motion.Exit(_bar, () => retired.TrySetResult(), scale: .985, y: 3, duration: 109);
                await retired.Task;
            }
            var discard = _isClosed || token.IsCancellationRequested;
            if (!_isClosed) Close();
            OriginalOffset = _join.OriginalOffset;
            if (!discard && _result.TrySetResult(assembled)) assembled = null;
            else _result.TrySetResult(null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _result.TrySetException(ex); }
        finally
        {
            assembled?.Dispose();
            _review?.Dispose();
            _preview.Dispose();
            _pending?.Dispose();
            _join.Dispose();
            _sampling.Dispose();
        }
    }
}

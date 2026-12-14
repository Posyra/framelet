using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Everywhere.Interop;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

/// <summary>Visible, user-driven scrolling. No clicks or synthetic scroll events. One capture or alignment at a time.</summary>
internal sealed class ScrollWindow : Window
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
    private readonly Button _pause, _undo, _align, _add, _finish, _select;
    private readonly WindowMotion _trajectory;
    private readonly Border _bar;
    private TaskCompletionSource? _retired;
    private bool _pickOnce, _correcting, _applying, _finishAfterAdjustment;
    private readonly Border _dot;
    private readonly StackPanel _panel;
    private readonly PixelRect _work;
    private readonly double _density;
    private readonly int _limit, _interval;
    private readonly bool _overlaps, _manual;
    private bool _started;
    private bool _isPaused, _isFinishing, _isClosed, _busy, _step, _isLimited;
    private bool? _lastPause;
    private int? _adjustment;
    private int _misses;
    private SKBitmap? _pending;
    private ScrollReview? _review;
    private PixelPoint _rest;
    private Task _worker = Task.CompletedTask;
    private const int BarHeight = 82;

    public ScrollWindow(SKBitmap first, Region? region, FrameletSettings settings, IWindowHelper helper,
        Func<CancellationToken, Task<SKBitmap>> grab, double scaling, CancellationToken token,
        Func<CancellationToken, Task<SKBitmap?>>? choose = null)
    {
        _sampling = CancellationTokenSource.CreateLinkedTokenSource(token);
        _limit = settings.MaxScrollFrames;
        _join = new ScrollJoiner(first, _limit);
        _grab = grab;
        _choose = choose;
        _manual = !region.HasValue;
        _isPaused = _manual;
        _interval = settings.ScrollInterval;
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
        var selection = region?.ScreenSelection ?? default;
        var placement = FloatingPlacement.Choose(Screens, FloatingPosition.Display, null, region?.ScreenSelection);
        _work = placement.Work;
        _density = region.HasValue ? scaling : placement.Density;
        Width = Math.Min(568, Math.Max(318, _work.Width / _density - 12));
        Height = BarHeight;
        var w = (int)Math.Ceiling(Width * _density);
        var h = (int)Math.Ceiling(Height * _density);
        var x = Math.Clamp(selection.Center.X - w / 2, _work.X, Math.Max(_work.X, _work.Right - w));
        var y = selection.Bottom + h + 15 <= _work.Bottom ? selection.Bottom + 12 : selection.Y - h - 12;
        if (y < _work.Y)
        {
            y = _work.Y + 6;
            if (selection.Right + w + 12 < _work.Right) x = selection.Right + 10;
            else if (selection.X - w - 12 > _work.X) x = selection.X - w - 10;
        }
        Position = _manual ? placement.Locate(Width, Height) : new(x, y);
        _overlaps = _manual || new PixelRect(x - 8, y - 8, w + 16, h + 16).Intersects(selection);
        _summary = _k.Text("", 13, _k.Ink, FontWeight.SemiBold).Named("ScrollSummary");
        _guide = _k.Text("", 11.5, _k.Muted, wrap: true).Named("ScrollGuide");
        _guide.MaxHeight = 33;
        _pause = _k.Button(Glyph.PlayerPause, null, Of("暂停或继续", "Pause or resume"), TogglePause, Tone.Soft, 30).Named("PauseScroll");
        _pause.IsVisible = !_manual;
        _add = _k.Button(Glyph.CameraPlus, null, Of("手动采集下一帧", "Capture the next frame"), () => _step = true, Tone.Accent, 30).Named("ScrollNext");
        _select = _k.Button(Glyph.Crop, null, Of("使用系统选区接一帧", "Pick the next frame manually"),
            () => { _pickOnce = true; _step = true; }, Tone.Soft, 30).Named("PickScroll");
        _select.IsVisible = false;
        _add.IsVisible = _manual;
        _undo = _k.Button(Glyph.ArrowBackUp, null, Of("撤回上次拼接", "Undo last join"), Undo, height: 30).Named("UndoScroll");
        _align = _k.Button(Glyph.AdjustmentsHorizontal, null, Of("手动调整接缝", "Align manually"), Review, height: 30).Named("ReviewScroll");
        _finish = _k.Button(Glyph.Check, Width < 430 ? null : Of("完成", "Finish"), Of("编辑长截图  F1", "Edit stitched image  F1"),
            () => Stop(true), Tone.Solid, 32).Named("FinishScroll");
        var cancel = _k.Button(Glyph.X, null, Of("取消", "Discard"), () => Stop(false), height: 30).Named("CancelScroll");
        _dot = new Border { Background = _k.Solid, Width = 8, Height = 8, CornerRadius = new CornerRadius(5) }.Center().Named("ScrollIndicator");
        var label = Col(4, Columns("Auto,*", 6, _dot, _summary), _guide).CenterLeft();
        var art = new Border { Child = _k.Icon(Glyph.ArrowsUpDown, 20, _k.Accent), Width = 36, Height = 40,
            Background = _k.Tint, CornerRadius = new CornerRadius(12), VerticalAlignment = VerticalAlignment.Center, IsVisible = Width >= 518 };
        var buttons = Row(3, _undo, _align, _pause, _add, _select, _finish, cancel);
        _panel = Col(10, Columns("Auto,*,Auto", 7, art, label, buttons));
        _panel.VerticalAlignment = VerticalAlignment.Top;
        _panel.Children[0].Height = 55;
        _bar = _k.Card(_panel, 17, 11, _k.Glass).Named("ScrollStatus");
        _bar.ClipToBounds = true;
        Content = _bar;
        KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            if (_review is not null) SkipReview();
            else Stop(false);
            args.Handled = true;
        };
        State(_manual ? NextFrame() : Of("在选区内向上或向下滚动", "Scroll up or down in the selection"));
        Opened += (_, _) =>
        {
            if (_started) return;
            _started = true;
            helper.SetWindowProperties(this, WindowInputMode.NonActivating, layer: WindowLayer.Overlay);
            _k.Motion.Enter(_bar, y: 5, scale: .985, duration: 155);
            _worker = SampleAsync();
        };
        Closed += (_, _) =>
        {
            _isClosed = true;
            if (!_sampling.IsCancellationRequested) _sampling.Cancel();
        };
    }

    public void Stop(bool keep)
    {
        if (_isClosed || _sampling.IsCancellationRequested) return;
        if (keep && (_adjustment is not null || _applying)) { _finishAfterAdjustment = true; return; }
        _isFinishing = keep;
        if (IsVisible && Opacity > 0)
        {
            _retired = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _k.Motion.Exit(_bar, () => _retired.TrySetResult(), scale: .985, y: 3, duration: 109);
        }
        _sampling.Cancel();
    }

    private static string NextFrame() => Of("滚动后点相机，选取相同大小的下一帧", "Scroll, then capture the same area with the camera");

    private void TogglePause()
    {
        if (_manual || _review is not null || _isLimited) return;
        _isPaused = !_isPaused;
        _step = _pickOnce = false;
        State(_isPaused ? Of("已暂停 · 可单次采集或继续", "Paused · Step or resume") : Of("继续沿相同方向滚动", "Keep scrolling in the same direction"));
    }

    private void State(string text)
    {
        var summary = Of($"长截图   {_join.Count}/{_limit}   ·   {_join.Width} × {_join.Height}", $"Scroll   {_join.Count}/{_limit}   ·   {_join.Width} × {_join.Height}");
        if (_summary.Text != summary && IsVisible) _k.Motion.Enter(_summary, y: 2, duration: 123);
        _summary.Text = summary;
        _dot.Background = _isPaused ? _k.Peach.Solid : _k.Solid;
        if (_guide.Text != text && IsVisible) _k.Motion.Enter(_guide, y: 2, duration: 135);
        _guide.Text = text;
        if (_lastPause != _isPaused)
        {
            _pause.Content = _k.Icon(_isPaused ? Glyph.PlayerPlay : Glyph.PlayerPause, 16);
            if (IsVisible && _pause.Content is Control icon) _k.Motion.Enter(icon, y: 0, scale: .83, duration: 134);
            _lastPause = _isPaused;
        }
        EnableActions();
    }

    private void EnableActions()
    {
        if (_isClosed || _sampling.IsCancellationRequested) return;
        var idle = !_busy && _review is null && _adjustment is null;
        _pause.IsEnabled = !_isLimited && _review is null && _adjustment is null;
        var step = _isPaused && !_isLimited && _review is null;
        _k.Motion.Present(_add, step, y: 2, scale: .97, duration: 120);
        _k.Motion.Present(_select, step && !_manual && _choose is not null, y: 2, scale: .97, duration: 126);
        _add.IsEnabled = _select.IsEnabled = idle && step;
        _undo.IsEnabled = idle && _join.CanUndo;
        _align.IsEnabled = idle && (_pending is not null || _join.CanUndo);
        if (idle) ToolTip.SetTip(_align, _pending is not null ? Of("手动对齐本帧", "Align this frame") :
            Of("查看并调整上一道接缝", "Review the last seam"));
        _finish.IsEnabled = _review is null && _adjustment is null && !_applying;
    }

    private void Undo()
    {
        if (_busy || _review is not null || !_join.Undo()) return;
        _isPaused = true;
        _isLimited = false;
        _pending?.Dispose();
        _pending = null;
        State(Of("已撤回 · 返回上一位置后继续", "Undone · Return to the last position, then resume"));
    }

    private void Review()
    {
        if (_busy || _review is not null || _adjustment is not null || _pending is null && !_join.CanUndo) return;
        _isPaused = true;
        _step = _pickOnce = false;
        _correcting = _pending is null;
        _trajectory.Complete();
        _rest = Position;
        _k.Motion.ClearOutgoing(_panel);
        _review = new ScrollReview(_k, _join, _pending, delta =>
        {
            _adjustment = delta;
            EndReview();
        }, SkipReview);
        _panel.Children.Add(_review);
        var height = Math.Max(BarHeight, Math.Min(322, _work.Height / _density - 10));
        var origin = new PixelPoint(Position.X, Math.Max(_work.Y, Math.Min(Position.Y, _work.Bottom - (int)Math.Ceiling(height * _density) - 4)));
        _trajectory.To(Width, height, origin, 203);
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
        _trajectory.To(Width, BarHeight, _rest, 176);
        State(_manual ? NextFrame() : Of("已暂停 · 点击继续", "Paused · Click to resume"));
    }

    private async Task<SKBitmap?> ReadAsync(CancellationToken token)
    {
        var pick = _manual || _pickOnce;
        _pickOnce = false;
        try
        {
            if (_overlaps || pick)
            {
                if (pick) Hide(); else Opacity = 0;
                await Task.Delay(65, token);
            }
            if (pick) return _choose is null ? null : await _choose(token);
            return await _grab(token);
        }
        finally
        {
            if (!_isClosed && (_overlaps || pick) && !token.IsCancellationRequested)
            {
                if (pick) { Show(); _k.Motion.Enter(_bar, y: 3, scale: .99, duration: 142); }
                else Opacity = 1;
            }
        }
    }

    private async Task SampleAsync()
    {
        var token = _sampling.Token;
        var lastProgress = Environment.TickCount64;
        var due = lastProgress + _interval;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var now = Environment.TickCount64;
                if (_review is not null || _adjustment is null && (_trajectory.Moving || !_step && (_isPaused || now < due)))
                {
                    await Task.Delay(_isPaused ? 70 : (int)Math.Clamp(due - now, 12, 100), token);
                    continue;
                }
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
                        State(Of("长时间未滚动，已暂停。可继续或完成。", "Paused after inactivity. Resume or finish."));
                        continue;
                    }
                    var received = forced.HasValue ? _pending : await ReadAsync(token);
                    if (forced.HasValue) _pending = null;
                    using var next = received;
                    if (!revise && (next is null || _isPaused && !single && forced is null)) continue;
                    token.ThrowIfCancellationRequested();
                    var result = await Task.Run(() => revise ? _join.CorrectLast(forced!.Value, token) : _join.Append(next!, token, forced), token);
                    if (_isClosed || token.IsCancellationRequested) continue;
                    _pending?.Dispose();
                    _pending = null;
                    switch (result)
                    {
                        case JoinState.Added:
                            lastProgress = Environment.TickCount64;
                            _misses = 0;
                            _isLimited = _join.Count >= _limit;
                            if (_isLimited) _isPaused = true;
                            var delta = $"{(_join.Direction > 0 ? "↓" : "↑")} {Math.Abs(_join.LastShift)} px";
                            State(revise ? Of($"接缝已更新 {delta}", $"Seam updated {delta}") : _isLimited ? Of("已达帧数上限，可撤回或完成", "Frame limit reached · Undo or finish") :
                                _manual ? NextFrame() : _isPaused ? Of($"已接上 {delta} · 暂停中", $"Joined {delta} · Paused") :
                                Of($"已接上 {delta} · 可继续滚动", $"Joined {delta} · Keep scrolling"));
                            break;
                        case JoinState.Unchanged when single:
                            goto case JoinState.Uncertain;
                        case JoinState.Unchanged:
                            _misses = 0;
                            State(_manual ? NextFrame() : Of("画面未变 · 继续滚动或完成", "No change · Scroll or finish"));
                            break;
                        case JoinState.Reversed:
                            State(Of("正在回滚 · 已保留原进度", "Scrolling back · Progress retained"));
                            break;
                        case JoinState.Uncertain:
                            _pending = next!.Copy();
                            _pending.SetImmutable();
                            if (++_misses >= 3 || _manual) _isPaused = true;
                            State(_isPaused ? Of("未对齐 · 点调节按钮手动拼接，或回滚后继续", "Paused · Adjust seam or scroll back and resume") :
                                Of("重叠不足 · 稍微回滚，或手动调整", "Scroll back a little or adjust the seam"));
                            break;
                        case JoinState.Resized:
                            _isPaused = true;
                            State(_manual ? Of("尺寸不同，请重新选取相同区域", "Different size · Select the same area again") :
                                Of("选区已变化 · 重新采集或完成", "Area changed · Retry or finish"));
                            break;
                        case JoinState.Limit:
                            _isPaused = _isLimited = true;
                            State(Of("已达图像上限 · 可撤回或完成", "Image limit reached · Undo or finish"));
                            break;
                    }
                }
                catch (Exception error) when (!token.IsCancellationRequested && error is not OutOfMemoryException)
                {
                    _isPaused = true;
                    State(!_manual && _choose is not null
                        ? Of("取屏失败 · 重试或用裁剪按钮手选一帧", "Capture failed · Retry or pick a frame")
                        : Of("本帧采集失败，已保留进度。点相机重试。", "Capture failed. Progress retained. Tap the camera to retry."));
                }
                finally
                {
                    _busy = _applying = false;
                    if (_finishAfterAdjustment) Stop(true);
                    EnableActions();
                    due = now + (_misses > 0 ? Math.Min(_interval, 230) : _interval);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _result.TrySetException(ex); }
        try
        {
            if (_retired is not null) await _retired.Task;
            if (!_isClosed) Close();
            OriginalOffset = _join.OriginalOffset;
            if (!_result.Task.IsCompleted) _result.TrySetResult(_isFinishing ? await Task.Run(_join.Finish) : null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _result.TrySetException(ex); }
        finally
        {
            _review?.Dispose();
            _pending?.Dispose();
            _join.Dispose();
            _sampling.Dispose();
        }
    }
}

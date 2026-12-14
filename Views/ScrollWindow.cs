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

/// <summary>One visible, short-lived manual-scroll session. No scroll events or clicks are generated.</summary>
internal sealed class ScrollWindow : Window
{
    public Task<SKBitmap?> Completion => _result.Task;

    private readonly TaskCompletionSource<SKBitmap?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _sampling;
    private readonly ScrollJoiner _join;
    private readonly Func<CancellationToken, Task<SKBitmap>> _grab;
    private readonly Kit _k;
    private readonly TextBlock _summary, _guide;
    private readonly Button _pause;
    private readonly TimeSpan _interval;
    private readonly bool _overlaps;
    private bool _isPaused, _isFinishing, _isClosed;
    private Task _worker = Task.CompletedTask;

    public ScrollWindow(SKBitmap first, Region region, FrameletSettings settings, IWindowHelper helper,
        Func<CancellationToken, Task<SKBitmap>> grab, double scaling, CancellationToken token)
    {
        _sampling = CancellationTokenSource.CreateLinkedTokenSource(token);
        _sampling.CancelAfter(TimeSpan.FromMinutes(4));
        _join = new ScrollJoiner(first, settings.MaxScrollFrames);
        _grab = grab;
        _interval = TimeSpan.FromMilliseconds(settings.ScrollInterval);
        _k = Kit.For(settings);
        RequestedThemeVariant = _k.Theme;
        Title = Of("帧贴 · 滚动长截图", "Framelet · Scrolling capture");
        Width = 468;
        Height = 82;
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var selection = region.ScreenSelection;
        var bounds = Screens.ScreenFromPoint(selection.Center)?.WorkingArea ?? region.Desktop;
        var w = (int)Math.Ceiling(Width * scaling);
        var h = (int)Math.Ceiling(Height * scaling);
        var x = Math.Clamp(selection.Center.X - w / 2, bounds.X, Math.Max(bounds.X, bounds.Right - w));
        var y = selection.Bottom + h + 15 <= bounds.Bottom ? selection.Bottom + 12 : selection.Y - h - 12;
        if (y < bounds.Y)
        {
            y = bounds.Y + 6;
            if (selection.Right + w + 12 < bounds.Right) x = selection.Right + 10;
            else if (selection.X - w - 12 > bounds.X) x = selection.X - w - 10;
        }
        Position = new(x, y);
        _overlaps = new PixelRect(x - 5, y - 5, w + 10, h + 10).Intersects(selection);
        _summary = _k.Text("", 13.5, _k.Ink, FontWeight.SemiBold);
        _guide = _k.Text("", 12, _k.Muted, wrap: true);
        _pause = _k.Button(Glyph.PlayerPause, null, Of("暂停或继续", "Pause or resume"), TogglePause, Tone.Soft, 32).Named("PauseScroll");
        var finish = _k.Button(Glyph.Check, Of("完成", "Finish"), Of("编辑长截图", "Edit stitched image"), () => Stop(true), Tone.Solid, 32).Named("FinishScroll");
        var cancel = _k.Button(Glyph.X, null, Of("取消", "Discard"), () => Stop(false), height: 32).Named("CancelScroll");
        var label = Col(4, _summary, _guide).CenterLeft();
        Content = _k.Card(Columns("Auto,*,Auto,Auto,Auto", 7, Brand.Mark(30).Center(), label, _pause, finish, cancel), 15, 10).Named("ScrollStatus");
        State(Of("在选区内缓慢向下滚动", "Scroll down slowly in the selected area"));
        Opened += (_, _) =>
        {
            helper.SetWindowProperties(this, WindowInputMode.NonActivating, layer: WindowLayer.Overlay);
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
        _isFinishing = keep;
        _sampling.Cancel();
        Hide();
    }

    private void TogglePause()
    {
        _isPaused = !_isPaused;
        State(_isPaused ? Of("已暂停 · 再次点击继续", "Paused · Click to resume") : Of("缓慢向下滚动", "Scroll down slowly"));
        _pause.Content = _k.Icon(_isPaused ? Glyph.PlayerPlay : Glyph.PlayerPause, 16);
    }

    private void State(string text)
    {
        _summary.Text = Of($"长截图  ·  {_join.Count} 帧  ·  {_join.Width} × {_join.Height}", $"Scroll  ·  {_join.Count} frames  ·  {_join.Width} × {_join.Height}");
        _guide.Text = text;
    }

    private async Task SampleAsync()
    {
        var token = _sampling.Token;
        Exception? failure = null;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(_interval, token);
                if (_isPaused) continue;
                SKBitmap next;
                try
                {
                    if (_overlaps)
                    {
                        Opacity = 0;
                        await Task.Delay(68, token);
                    }
                    next = await _grab(token);
                }
                finally { if (!_isClosed && _overlaps) Opacity = 1; }
                using (next)
                {
                    if (_isPaused) continue;
                    var result = await Task.Run(() => _join.Append(next, token), token);
                    if (_isClosed || _isPaused) continue;
                    switch (result)
                    {
                        case JoinState.Added: State(Of("已拼接 · 可继续滚动", "Joined · Keep scrolling")); break;
                        case JoinState.Uncertain: State(Of("重叠不足，请向上回滚一小段", "Not enough overlap. Scroll back slightly.")); break;
                        case JoinState.Resized:
                        case JoinState.Limit:
                            State(Of("已达上限 · 点击完成或取消", "Limit reached · Finish or cancel"));
                            _pause.IsEnabled = false;
                            _isPaused = true;
                            break;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) { failure = ex; }
        try
        {
            if (!_isClosed) Close();
            if (failure is not null) _result.TrySetException(failure);
            else _result.TrySetResult(_isFinishing ? await Task.Run(_join.Finish) : null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _result.TrySetException(ex); }
        finally
        {
            _join.Dispose();
            _sampling.Dispose();
        }
    }
}

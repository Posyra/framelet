using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Everywhere.Chat;
using Everywhere.Interop;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

internal sealed partial class FrameletSession
{
    private async Task CaptureAsync(CaptureMode mode, bool fromMain, bool ask, bool scroll, int delay, CancellationToken token, PixelPoint? target,
        DraftDestination? draft = null)
    {
        if (_isPicking || _scroll is not null) return;
        using var scope = CancellationTokenSource.CreateLinkedTokenSource(token);
        _picking = scope;
        _isPicking = true;
        Notify();
        try
        {
            Grab? frame;
            using (Conceal(fromMain))
            {
                await CountdownAsync(delay, scope);
                await Task.Delay(75, scope.Token);
                frame = await _capture.SelectAsync(mode, scroll, scope.Token, target);
            }
            if (frame is null) return;
            if (scope.IsCancellationRequested) { frame.Pixels.Dispose(); return; }
            Open(frame, ask, scroll, true, fromMain, draft: draft);
        }
        catch (OperationCanceledException) when (scope.IsCancellationRequested) { }
        catch (UserNotice) { throw; }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _logger.LogWarning("Desktop capture was unavailable ({FailureKind}).", e.GetType().Name);
            throw new UserNotice(OperatingSystem.IsMacOS() ? Of("未能截屏，请在系统设置中为 Everywhere 允许录屏，并检查辅助功能权限。",
                "Could not capture. Check Screen Recording and Accessibility for Everywhere in System Settings.") :
                Of("桌面暂不支持此选取方式。可尝试宿主选区、导入图片或从剪贴板编辑。", "Capture unavailable. Try the host picker, import a file or edit from the clipboard."));
        }
        finally
        {
            _isPicking = false;
            _picking = null;
            Notify();
        }
    }

    private async Task CountdownAsync(int seconds, CancellationTokenSource scope)
    {
        if (seconds <= 0) return;
        var timer = new Feedback(Settings, _windows, Label(seconds), false, scope.Cancel, Pointer());
        try
        {
            timer.Show();
            for (var left = seconds; left > 0; left--)
            {
                timer.SetMessage(Label(left));
                await Task.Delay(1000, scope.Token);
            }
        }
        finally { timer.Close(); }
        static string Label(int left) => Of($"{left} 秒后截图", $"Capture in {left} s");
    }

    private IDisposable Conceal(bool fromMain)
    {
        _feedback?.Close();
        // Keep clipboard contents out of the frozen pixels even when outside dismissal is off.
        _picker?.Close();
        var hidden = new List<PinWindow>();
        Window? main = null;
        ChatWindow? chat = null;
        if (Settings.ShouldHidePins)
        {
            foreach (var pin in Board.Pins.Where(p => p.IsVisible).ToArray())
            {
                if (!pin.IsHidden && !pin.IsDismissing) hidden.Add(pin);
                pin.Hide();
                if (pin.IsDismissing && !pin.IsClosed) pin.Close();
            }
        }
        if (Settings.ShouldHideChat && _services.GetService<ChatWindow>() is { } current && _windows.GetEffectiveVisible(current))
        {
            chat = current;
            _windows.SetCloaked(current, true);
        }
        if (fromMain && Settings.ShouldHideMain && _main?.TryGetTarget(out var active) == true && active.IsVisible)
        {
            main = active;
            main.Hide();
        }
        var bubble = ChatletBridge.BeginCapture(Settings.ShouldHideChatlet);
        return new Restore(() =>
        {
            if (main is { IsVisible: false, PlatformImpl: not null }) main.Show();
            if (chat is not null && !_windows.GetEffectiveVisible(chat)) _windows.SetCloaked(chat, false);
            foreach (var pin in hidden)
                if (!pin.IsClosed && !pin.IsVisible) pin.Show();
            bubble?.Dispose();
        });
    }

    private async Task RepeatAsync(bool fromMain, CancellationToken token)
    {
        if (IsCapturing) return;
        if (_last is not { } region) throw new UserNotice(Of("请先用冻结屏幕模式完成一次截图。", "Complete a frozen screen capture first."));
        _isPicking = true;
        Notify();
        try
        {
            SKBitmap pixels;
            using (Conceal(fromMain))
            {
                await Task.Delay(85, token);
                pixels = await _capture.AgainAsync(region, token);
            }
            Open(new(pixels), fresh: true);
        }
        finally { _isPicking = false; Notify(); }
    }

    private double Scaling(PixelRect desktop)
    {
        if (OperatingSystem.IsMacOS()) return 1;
        return _services.GetRequiredService<ChatWindow>().Screens.ScreenFromPoint(desktop.Center)?.Scaling ?? 1;
    }

    private void Open(Grab frame, bool ask = false, bool scroll = false, bool fresh = false, bool fromMain = false, ScrollSeed? seed = null, int offset = 0,
        DraftDestination? draft = null)
    {
        if (_isStopping || _lifetime.IsCancellationRequested) { frame.Pixels.Dispose(); return; }
        if (_editors.Count >= 8) { frame.Pixels.Dispose(); throw new UserNotice(Of("请先关闭部分编辑窗口。", "Close an editor before opening another.")); }
        using var framework = AssemblyLoadContext.EnterContextualReflection(null);
        EditorWindow? editor = null;
        try
        {
            var scale = frame.Desktop is { } bounds ? Scaling(bounds) : 1;
            editor = new EditorWindow(frame.Pixels, Settings, Assistant,
                (owner, result, token) => DeliverAsync(owner, result, token, draft), frame.Desktop, frame.WindowHint,
                ask, scroll, fresh, scale, attach: draft is not null,
                captureNavigation: _services.GetRequiredService<IChatContextManager>().CaptureNavigationSnapshot);
            if (seed is not null) editor.RestoreScroll(seed, offset);
            _editors.Add(editor);
            editor.Closed += EditorClosed;
            editor.SwitchRequested += (mode, target) =>
            {
                editor.Close();
                Dispatcher.UIThread.Post(() => Run(ct => CaptureAsync(mode, fromMain, ask, scroll && target is not null, 0, ct, target, draft)));
            };
            if (frame.Desktop is not null)
            {
                _windows.SetWindowProperties(editor, WindowInputMode.Normal, layer: WindowLayer.Overlay);
                editor.TextInputModeChanged += typing => _windows.SetWindowProperties(editor, layer: typing ? WindowLayer.Normal : WindowLayer.Overlay);
                TrackDisplays(editor, frame.Desktop.Value);
            }
            editor.Show();
            _windows.BringToForeground(editor);
        }
        catch
        {
            if (editor is not null) editor.Close();
            else frame.Pixels.Dispose();
            throw;
        }
    }

    private void TrackDisplays(EditorWindow editor, PixelRect active)
    {
        var screens = editor.Screens;
        if (!screens.All.Any(s => s.Bounds == active)) return;
        var shades = new List<DisplayShade>();
        var kit = Ui.Kit.For(Settings);
        var previous = Array.Empty<(PixelRect Bounds, double Scaling)>();
        var stopped = false;
        var queued = false;
        void Clear()
        {
            foreach (var shade in shades) shade.Close();
            shades.Clear();
        }
        void Stop()
        {
            stopped = true;
            screens.Changed -= ChangedScreens;
            Clear();
        }
        void Place()
        {
            queued = false;
            if (stopped) return;
            var all = screens.All.Select(s => (s.Bounds, s.Scaling)).ToArray();
            if (all.Length == 0 || previous.SequenceEqual(all)) return;
            previous = all;
            if (!all.Any(s => s.Bounds == active))
            {
                Stop();
                var main = screens.Primary ?? screens.All[0];
                _windows.SetWindowProperties(editor, layer: WindowLayer.Normal);
                editor.DetachDisplay(main.WorkingArea, OperatingSystem.IsMacOS() ? 1 : main.Scaling);
                return;
            }
            Clear();
            if (!Settings.ShadeOtherDisplays) return;
            foreach (var other in DisplayShade.OtherScreens(active, all.Select(s => s.Bounds)))
            {
                try
                {
                    var shade = new DisplayShade(other, Scaling(other), kit, Settings.DimPercent, _windows, editor.SwitchDisplay);
                    shades.Add(shade);
                    shade.Show();
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    Clear();
                    _logger.LogWarning("Secondary display masks unavailable ({FailureKind}).", error.GetType().Name);
                    return;
                }
            }
        }
        void ChangedScreens(object? sender, EventArgs args)
        {
            if (stopped || queued) return;
            queued = true;
            Dispatcher.UIThread.Post(Place, DispatcherPriority.Loaded);
        }
        editor.Closed += (_, _) => Stop();
        screens.Changed += ChangedScreens;
        Place();
    }

    private void EditorClosed(object? sender, EventArgs args)
    {
        if (sender is not EditorWindow editor || !_editors.Remove(editor)) return;
        editor.Closed -= EditorClosed;
        if (!editor.Pending.IsCompletedSuccessfully) _jobs.Add(editor.Pending);
    }

    private async Task<bool> DeliverAsync(EditorWindow editor, EditorResult result, CancellationToken token, DraftDestination? draft)
    {
        token.ThrowIfCancellationRequested();
        if (result.Action == EditorAction.Color && result.Color is { } color)
        {
            await Clipboard.WriteAsync(Clip.Plain(color), token);
            Tell(Of("已复制 ", "Copied ") + color);
            return true;
        }
        var region = editor.DesktopBounds is { } screen ? new Region(screen, editor.SourceSize, result.Selection) : (Region?)null;
        if (result is { Action: EditorAction.Scroll, Scroll: { } seed, Sample: { } first })
        {
            if (IsCapturing || !editor.IsVisible) return false;
            if (region is { } crop) _last = crop;
            var retained = CaptureSurface.Rows(first, 0, first.Height);
            // The capture belongs to the pending transition until the frozen
            // overlay and every secondary shade have retired.
            editor.Closed += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                if (IsCapturing || _isStopping || _lifetime.IsCancellationRequested) retained.Dispose();
                else Run(ct => ScrollAsync(retained, region, seed, ct, draft));
            });
            return true;
        }
        if (result.Export is { } page)
        {
            var budget = Settings.HistoryLimit == 0 ? 0 : Settings.HistoryMegabytes * 1024L * 1024L;
            var export = new SaveImage(page, budget);
            if (result.Action == EditorAction.Save) await SaveAsync(export, token);
            else if (result.Action == EditorAction.SaveAs)
            {
                if (region is not null) _windows.SetWindowProperties(editor, layer: WindowLayer.Normal);
                try { if (!await SaveAsAsync(editor, export, token)) return false; }
                finally { if (region is not null && editor.IsVisible) _windows.SetWindowProperties(editor, layer: WindowLayer.Overlay); }
            }
            else return false;
            if (region is not null) _last = region;
            if (!_isStopping && Settings.HistoryLimit > 0 && export.Recent is { } saved) Recent.History.Remember(saved);
            Notify();
            return true;
        }
        if (result.Image is not { } image) return false;
        switch (result.Action)
        {
            case EditorAction.Attach when draft is not null:
                if (!Settings.ShowChatTools) throw new UserNotice(Of("帧贴的聊天工具已关闭。", "Framelet chat tools are off."));
                await draft.AppendAsync(_services, image, Settings.AiMaxSide, token, () => Settings.ShowChatTools && !_isStopping);
                Tell(Of("已添加到草稿", "Added to draft"));
                break;
            case EditorAction.Copy:
                await Clipboard.WriteAsync(image, token);
                Tell(Of("已复制 ", "Copied ") + image.Dimensions);
                break;
            case EditorAction.Pin:
                await Board.AddAsync(image, token, region?.PinBounds(image.Width, image.Height));
                if (Settings.ShouldCopyPinned) await Clipboard.WriteAsync(image, token);
                break;
            case EditorAction.Ask when result.Question is { } question:
                await _ask.HandOffAsync(image, question, token);
                break;
            case EditorAction.Save:
                await SaveAsync(image, token);
                break;
            case EditorAction.SaveAs:
                if (region is not null) _windows.SetWindowProperties(editor, layer: WindowLayer.Normal);
                try { if (!await SaveAsAsync(editor, image, token)) return false; }
                finally { if (region is not null && editor.IsVisible) _windows.SetWindowProperties(editor, layer: WindowLayer.Overlay); }
                break;
            default: return false;
        }
        if (region is not null) _last = region;
        if (!_isStopping && Settings.HistoryLimit > 0) Recent.History.Remember(image);
        Notify();
        return true;
    }

    private async Task ScrollAsync(SKBitmap initial, Region? region, ScrollSeed seed, CancellationToken token, DraftDestination? draft)
    {
        SKBitmap? assembled;
        var offset = 0;
        _isPicking = true;
        try
        {
            using var hidden = Conceal(true);
            try
            {
                _scroll = new ScrollWindow(initial, region, Settings, _windows,
                    ct => _capture.AgainAsync(region!.Value, ct), region is { } area ? Scaling(area.Desktop) : 1, token,
                    async ct => (await _capture.SelectAsync(CaptureMode.Native, false, ct))?.Pixels);
                _scroll.Show();
                Notify();
                assembled = await _scroll.Completion;
                offset = _scroll.OriginalOffset;
            }
            catch { initial.Dispose(); throw; }
        }
        finally { _scroll = null; _isPicking = false; Notify(); }
        if (assembled is not null) Open(new(assembled), seed: seed, offset: offset, draft: draft);
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}

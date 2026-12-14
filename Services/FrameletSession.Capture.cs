using System.Runtime.Loader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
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
    private async Task CaptureAsync(CaptureMode mode, bool fromMain, bool ask, bool scroll, int delay, CancellationToken token)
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
                frame = await _capture.SelectAsync(mode, scroll, scope.Token);
            }
            if (frame is null) return;
            if (scope.IsCancellationRequested) { frame.Pixels.Dispose(); return; }
            Open(frame, ask, scroll, true, fromMain);
        }
        catch (OperationCanceledException) when (scope.IsCancellationRequested) { }
        catch (UserNotice) { throw; }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _logger.LogWarning("Desktop capture was unavailable ({FailureKind}).", e.GetType().Name);
            throw new UserNotice(OperatingSystem.IsMacOS() ? Of("未能截屏，请在系统设置中为 EveryWhere 允许录屏，并检查辅助功能权限。",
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
        var timer = new Feedback(Settings, _windows, Label(seconds), false, scope.Cancel);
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
        var hidden = new List<PinWindow>();
        Window? main = null;
        ChatWindow? chat = null;
        if (Settings.ShouldHidePins)
        {
            foreach (var pin in Board.Pins.Where(p => p.IsVisible).ToArray())
            {
                pin.Hide();
                hidden.Add(pin);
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
        return new Restore(() =>
        {
            if (main is { IsVisible: false, PlatformImpl: not null }) main.Show();
            if (chat is not null && !_windows.GetEffectiveVisible(chat)) _windows.SetCloaked(chat, false);
            foreach (var pin in hidden)
                if (!pin.IsClosed && !pin.IsVisible) pin.Show();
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

    private void Open(Grab frame, bool ask = false, bool scroll = false, bool fresh = false, bool fromMain = false)
    {
        if (_isStopping || _lifetime.IsCancellationRequested) { frame.Pixels.Dispose(); return; }
        if (_editors.Count >= 8) { frame.Pixels.Dispose(); throw new UserNotice(Of("请先关闭部分编辑窗口。", "Close an editor before opening another.")); }
        using var framework = AssemblyLoadContext.EnterContextualReflection(null);
        EditorWindow? editor = null;
        try
        {
            var scale = frame.Desktop is { } bounds ? Scaling(bounds) : 1;
            editor = new EditorWindow(frame.Pixels, Settings, Assistant, DeliverAsync, frame.Desktop, frame.WindowHint, ask, scroll, fresh, scale);
            _editors.Add(editor);
            editor.Closed += EditorClosed;
            editor.SwitchRequested += mode =>
            {
                editor.Close();
                Dispatcher.UIThread.Post(() => Capture(mode, fromMain, ask, false, 0));
            };
            if (frame.Desktop is not null)
            {
                _windows.SetWindowProperties(editor, WindowInputMode.Normal, layer: WindowLayer.Overlay);
                editor.TextInputModeChanged += typing => _windows.SetWindowProperties(editor, layer: typing ? WindowLayer.Normal : WindowLayer.Overlay);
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

    private void EditorClosed(object? sender, EventArgs args)
    {
        if (sender is not EditorWindow editor || !_editors.Remove(editor)) return;
        editor.Closed -= EditorClosed;
        if (!editor.Pending.IsCompletedSuccessfully) _jobs.Add(editor.Pending);
    }

    private async Task<bool> DeliverAsync(EditorWindow editor, EditorResult result, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (result.Action == EditorAction.Color && result.Color is { } color)
        {
            await Clipboard.WriteAsync(Clip.Plain(color), token);
            Tell(Of("已复制 ", "Copied ") + color);
            return true;
        }
        if (result.Image is not { } image) return false;
        var region = editor.DesktopBounds is { } screen ? new Region(screen, editor.SourceSize, result.Selection) : (Region?)null;
        switch (result.Action)
        {
            case EditorAction.Copy:
                await Clipboard.WriteAsync(image, token);
                Tell(Of("已复制 ", "Copied ") + image.Dimensions);
                break;
            case EditorAction.Pin:
                await Board.AddAsync(image, token, region?.ScreenSelection);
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
            case EditorAction.Scroll when region is { } crop:
                if (crop.Selection.Width < 48 || crop.Selection.Height < 80)
                    throw new UserNotice(Of("请至少框选 48 × 80 像素的滚动内容。", "Select at least 48 × 80 pixels of scrolling content."));
                _last = crop;
                Dispatcher.UIThread.Post(() => Run(ct => ScrollAsync(image, crop, ct)));
                return true;
            default: return false;
        }
        if (region is not null) _last = region;
        if (!_isStopping && Settings.HistoryLimit > 0) Recent.History.Remember(image);
        Notify();
        return true;
    }

    private async Task ScrollAsync(Clip first, Region region, CancellationToken token)
    {
        if (IsCapturing) return;
        SKBitmap? assembled;
        using (Conceal(true))
        {
            var initial = await Task.Run(() => first.Open(22), token);
            if (token.IsCancellationRequested) { initial.Dispose(); return; }
            try
            {
                _scroll = new ScrollWindow(initial, region, Settings, _windows, ct => _capture.AgainAsync(region, ct), Scaling(region.Desktop), token);
                _scroll.Show();
                Notify();
                assembled = await _scroll.Completion;
            }
            catch { initial.Dispose(); throw; }
            finally { _scroll = null; Notify(); }
        }
        if (assembled is not null) Open(new(assembled));
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}

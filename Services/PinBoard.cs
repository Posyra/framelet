using Avalonia;
using Everywhere.Interop;
using Posyra.Framelet.Core;
using Posyra.Framelet.Views;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

internal sealed class PinBoard(FrameletSettings settings, IWindowHelper helper, Func<PixelPoint?>? pointer = null) : IDisposable
{
    public IReadOnlyList<PinWindow> Pins => _pins;
    public event Action? Changed;
    public event Action<PinWindow, PinAction>? Requested;

    private readonly List<PinWindow> _pins = [];
    private bool _isDisposed;
    private int _opening;

    public async Task<PinWindow> AddAsync(Clip clip, CancellationToken token, PixelRect? selection = null)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (clip.Kind != ClipKind.Image && !settings.CanPinText) throw new UserNotice(Of("已关闭文字贴图。", "Text pins are disabled."));
        if (_pins.Count + _opening >= settings.PinLimit)
            throw new UserNotice(Of("已达到贴图上限，请先关闭一张贴图。", "Pin limit reached. Close a pin first."));
        var size = settings.NoteSize;
        if (!settings.IsPinOnSelection) selection = null;
        var cursor = selection is null && settings.PinPosition != FloatingPosition.Primary ? pointer?.Invoke() : null;
        _opening++;
        try
        {
            using var pixels = await Task.Run(() => clip.Open(size), token);
            var picture = clip.Kind == ClipKind.Image ? clip : await Task.Run(() => Clip.Picture(pixels), token);
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            var total = _pins.Sum(p => (long)p.Picture.Width * p.Picture.Height) + (long)picture.Width * picture.Height;
            if (total > 100_000_000) throw new UserNotice(Of("贴图像素总量过大，请关闭部分大图。", "Close a large pin to free memory."));
            var window = new PinWindow(clip, picture, pixels, settings, helper, _pins.Count, cursor, selection);
            _pins.Add(window);
            window.Closed += Closed;
            window.ActionRequested += Request;
            window.StateChanged += Notify;
            try { window.Show(); }
            catch { window.Close(); throw; }
            Notify();
            return window;
        }
        finally { _opening--; }
    }

    private void Closed(object? sender, EventArgs args)
    {
        if (sender is not PinWindow window) return;
        window.Closed -= Closed;
        window.ActionRequested -= Request;
        window.StateChanged -= Notify;
        _pins.Remove(window);
        Notify();
    }

    private void Notify() => Changed?.Invoke();
    private void Request(PinWindow window, PinAction action) => Requested?.Invoke(window, action);

    public void ToggleAll()
    {
        var show = _pins.Any(p => p.IsHidden || p.IsThrough);
        foreach (var pin in _pins.ToArray())
        {
            if (show) pin.RestoreInput();
            else pin.ToggleVisibility();
        }
        Notify();
    }

    public void DismissAll()
    {
        foreach (var window in _pins.ToArray()) window.Dismiss();
    }

    public void CloseAll()
    {
        foreach (var window in _pins.ToArray()) window.Close();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        Changed = null;
        Requested = null;
        CloseAll();
    }
}

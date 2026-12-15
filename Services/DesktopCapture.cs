using Avalonia;
using Everywhere.Automation;
using Everywhere.Extensions;
using Everywhere.Interop;
using Everywhere.ProcessIsolation.Automation;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

internal readonly record struct Region(PixelRect Desktop, Box Source, Box Selection)
{
    public PixelRect ScreenSelection
    {
        get
        {
            var x = (double)Desktop.Width / Source.Width;
            var y = (double)Desktop.Height / Source.Height;
            var left = (int)Math.Floor(Selection.X * x);
            var top = (int)Math.Floor(Selection.Y * y);
            return new(Desktop.X + left, Desktop.Y + top, (int)Math.Ceiling(Selection.Right * x) - left, (int)Math.Ceiling(Selection.Bottom * y) - top);
        }
    }

    // Grow the display footprint, not the capture region. At 100% a transparent
    // margin must sit outside the selected pixels, never squeeze the subject inward.
    public PixelRect PinBounds(int outputWidth, int outputHeight)
    {
        var insetX = Math.Max(0, outputWidth - Selection.Width) / 2;
        var insetY = Math.Max(0, outputHeight - Selection.Height) / 2;
        if (insetX == 0 && insetY == 0) return ScreenSelection;
        var frame = new Box(Selection.X - insetX, Selection.Y - insetY,
            Selection.Width + 2 * insetX, Selection.Height + 2 * insetY);
        return (this with { Selection = frame }).ScreenSelection;
    }

    public static Box ToSource(PixelRect desktop, Box image, PixelRect window)
    {
        var ratioX = image.Width / (double)desktop.Width;
        var ratioY = image.Height / (double)desktop.Height;
        return Box.Between(new((float)((window.X - desktop.X) * ratioX), (float)((window.Y - desktop.Y) * ratioY)),
            new((float)((window.Right - desktop.X) * ratioX), (float)((window.Bottom - desktop.Y) * ratioY))).Intersect(image);
    }
}

internal sealed record Grab(SKBitmap Pixels, PixelRect? Desktop = null, Box? WindowHint = null);

/// <summary>Borrow an Automation Host anchor for a single screen capture. No UI text or accessibility tree is requested.</summary>
internal sealed class DesktopCapture(ChatVisualService visual, IScreenSelectionService selector)
{
    private static readonly VisualElementQueryRequest BoundsOnly = new(VisualElementFields.Bounds, 0);

    public async Task<Grab?> SelectAsync(CaptureMode mode, bool requiresGeometry, CancellationToken token, PixelPoint? target = null)
    {
        if (mode is CaptureMode.Freeze or CaptureMode.Screen || requiresGeometry)
        {
            try
            {
                var locator = target is { } point ? VisualElementLocator.FromPoint(point) : VisualElementLocator.Pointer;
                var frame = await CaptureAsync(locator, null, token);
                if (target is { } expected && frame.Desktop?.Contains(expected) != true)
                {
                    frame.Pixels.Dispose();
                    throw new InvalidOperationException("Display topology changed during capture.");
                }
                if (mode == CaptureMode.Screen && !requiresGeometry) return new(frame.Pixels);
                try
                {
                    using var hintTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    hintTimeout.CancelAfter(130);
                    var current = await visual.ObserveElementAsync(locator, VisualElementResolution.TopLevel, BoundsOnly, hintTimeout.Token);
                    if (current?.Bounds is { } window && frame.Desktop is { } desktop)
                    {
                        var hint = Region.ToSource(desktop, new(0, 0, frame.Pixels.Width, frame.Pixels.Height), window);
                        if (hint.Width > 18 && hint.Height > 18) return frame with { WindowHint = hint };
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException && !token.IsCancellationRequested) { }
                catch { frame.Pixels.Dispose(); throw; }
                return frame;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException && !token.IsCancellationRequested)
            {
                // A user-directed capture can still be extended one frame at a time.
                // There is no polling when the host cannot supply a stable screen anchor.
                // A host or desktop might support only its interactive picker. Never silently substitute a full display for a crop.
            }
        }
        var picker = mode switch
        {
            CaptureMode.Element => ScreenSelectionMode.Element,
            CaptureMode.Window => ScreenSelectionMode.Window,
            CaptureMode.Screen => ScreenSelectionMode.Screen,
            _ => ScreenSelectionMode.Free
        };
        try
        {
            using var bitmap = await selector.TakeScreenshotAsync(visual.AcquisitionContext, picker, token);
            return bitmap is null ? null : new Grab(await Task.Run(() => Pixels.FromAvalonia(bitmap, desktop: true), token));
        }
        catch (Exception ex) when (DesktopPortal.IsWayland && ex is not (OperationCanceledException or OutOfMemoryException))
        {
            var bitmap = await DesktopPortal.ScreenshotAsync(token);
            return bitmap is null ? null : new Grab(bitmap);
        }
    }

    public async Task<SKBitmap> AgainAsync(Region region, CancellationToken token)
    {
        var frame = await CaptureAsync(VisualElementLocator.FromPoint(region.Desktop.Center), region, token);
        return frame.Pixels;
    }

    private async Task<Grab> CaptureAsync(VisualElementLocator locator, Region? region, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        using var anchor = await visual.AcquireAnchorAsync(locator, VisualElementResolution.Screen, BoundsOnly, timeout.Token).ConfigureAwait(false);
        if (anchor is null) throw new InvalidOperationException("No desktop anchor.");
        using var source = await visual.AcquisitionContext.CaptureAnchorAsync(anchor, timeout.Token).ConfigureAwait(false);
        var desktop = source.Bounds;
        var size = new Box(0, 0, source.Size.Width, source.Size.Height);
        CaptureSurface.ValidateSample(size.Width, size.Height);
        if (desktop.Width <= 0 || desktop.Height <= 0) throw new InvalidDataException("Empty desktop bounds.");
        if (region is { } previous && (desktop != previous.Desktop || previous.Source != size ||
            previous.Selection != previous.Selection.Intersect(size) || !previous.Selection.HasArea))
            throw new UserNotice(Of("显示器位置或缩放已改变，请重新框选。", "The display layout or scale changed. Select the area again."));
        var captured = await Task.Run(() =>
        {
            using var image = source.ToSKImage() ?? throw new InvalidDataException("Empty screen capture.");
            return CaptureSurface.Sample(image, region?.Selection ?? size, timeout.Token);
        }, timeout.Token).ConfigureAwait(false);
        return new(captured, desktop);
    }
}

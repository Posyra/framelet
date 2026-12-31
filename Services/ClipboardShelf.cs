using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

internal readonly record struct ClipboardWrite(int Serial, long? Stamp, Clip Item, IAsyncDataTransfer Transfer);

/// <summary>Session clipboard history with explicit local favorites. Never log clipboard data or file paths.</summary>
internal sealed partial class ClipboardShelf(IClipboard clipboard, FrameletSettings settings, string dataDirectory, Func<long?> sequence, Func<bool> isPrivate,
    Action? synchronize = null) : IAsyncDisposable
{
    public ClipList History { get; } = new();
    public bool IsPaused { get; private set; }
    public bool IsEnabled => settings.IsClipboardEnabled;
    public bool HasReadError { get; private set; }
    public event Action? StatusChanged;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private Task _scan = Task.CompletedTask;
    private long? _stamp;
    private string? _lastId;
    private DateTimeOffset _nextExpiry;
    private DateTimeOffset _nextImage;
    private Bitmap? _ownedBitmap;
    private ClipboardWrite? _pageWrite;
    private static readonly DataFormat<byte[]> PageFormat = DataFormat.CreateBytesPlatformFormat(
        OperatingSystem.IsMacOS() ? "public.png" : OperatingSystem.IsWindows() ? "PNG" : "image/png");
    private int _generation;
    private int _writes;
    private bool _isStarted;
    private bool _isDisposed;
    private bool _isWriting;
    private bool _skipUnstamped;

    public void Start()
    {
        if (_isStarted) return;
        _isStarted = true;
        _timer.Tick += Tick;
        Configure();
    }

    public void Configure()
    {
        if (_isDisposed) return;
        var now = DateTimeOffset.Now;
        History.Configure(IsEnabled ? settings.ClipboardCount : 0, settings.ClipboardMB * 1024L * 1024L,
            TimeSpan.FromMinutes(settings.ClipboardMinutes), now);
        ConfigureFavorites();
        _generation++;
        if (!IsEnabled || IsPaused)
        {
            _timer.Stop();
            if (!IsEnabled) { _lastId = null; IsPaused = false; }
        }
        else if (_isStarted && !_timer.IsEnabled)
        {
            // Do not retroactively collect anything copied before enabling or while paused.
            _stamp = sequence();
            _skipUnstamped = _stamp is null;
            _timer.Interval = TimeSpan.FromMilliseconds(_stamp is null ? 700 : 310);
            _timer.Start();
        }
        StatusChanged?.Invoke();
    }

    public void SetPaused(bool paused)
    {
        IsPaused = paused;
        Configure();
    }

    public void Clear()
    {
        _generation++;
        _stamp = sequence();
        _skipUnstamped = _stamp is null;
        History.RemoveWhere(item => !History.IsStarred(item));
    }

    private void Tick(object? sender, EventArgs args)
    {
        if (DateTimeOffset.Now >= _nextExpiry)
        {
            _nextExpiry = DateTimeOffset.Now.AddSeconds(15);
            History.Prune(DateTimeOffset.Now);
        }
        if (_scan.IsCompleted && !_isWriting) _scan = ScanAsync();
    }

    public void RequestRefresh()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_isDisposed && IsEnabled && !IsPaused && _scan.IsCompleted && !_isWriting) _scan = ScanAsync();
        }, DispatcherPriority.Background);
    }

    public async Task RefreshAsync()
    {
        if (!IsEnabled || IsPaused || _isDisposed || _isWriting) return;
        await _scan;
        if (!_scan.IsCompleted || IsPaused || _isDisposed || _isWriting) return;
        _scan = ScanAsync();
        await _scan;
    }

    private async Task ScanAsync()
    {
        var generation = _generation;
        try
        {
            if (!IsEnabled || _isDisposed || IsPaused) return;
            var stamp = sequence();
            if (stamp is not null && stamp == _stamp) return;
            if (_pageWrite is { } previous && stamp != previous.Stamp) _pageWrite = null;
            if (isPrivate()) { _stamp = stamp; _lastId = null; _skipUnstamped = false; return; }
            var entry = await ReadAsync(false, _stop.Token);
            if (generation != _generation || _isWriting || _isDisposed || stamp != sequence() || isPrivate()) return;
            _stamp = stamp;
            if (HasReadError) { HasReadError = false; StatusChanged?.Invoke(); }
            if (entry is null) { _skipUnstamped = false; return; }
            var repeating = stamp is null && entry.Id == _lastId;
            _lastId = entry.Id;
            if (_skipUnstamped) { _skipUnstamped = false; return; }
            if (!repeating) History.Remember(entry);
        }
        catch (OperationCanceledException) when (_isDisposed) { }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Another application can own the clipboard temporarily. Retry without logging data or filenames.
            if (!HasReadError) { HasReadError = true; StatusChanged?.Invoke(); }
        }
    }

    public Task<Clip?> LatestAsync(CancellationToken token) => ReadAsync(true, token);

    private async Task<Clip?> ReadAsync(bool isExplicit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var source = await clipboard.TryGetDataAsync().WaitAsync(token);
        if (source is null) return null;
        var formats = source.Formats;
        if (!isExplicit && formats.Any(f => ClipPrivacy.IsExcludedFormat(f.Identifier))) return null;
        if (_pageWrite is { } written && IsCurrent(written) &&
            (written.Stamp.HasValue || await HasPageAsync(source, written.Item, token)))
            return isExplicit ? written.Item : null;
        if (formats.Contains(DataFormat.Bitmap) && (isExplicit || settings.CanRememberImages))
        {
            if (!isExplicit && sequence() is null)
            {
                if (_nextImage > DateTimeOffset.Now) return null;
                _nextImage = DateTimeOffset.Now.AddSeconds(2);
            }
            // In-process clipboard objects are borrowed. The same Bitmap can be returned on the next read.
            var image = await source.TryGetBitmapAsync().WaitAsync(token);
            if (image is not null)
            {
                var size = image.PixelSize;
                if (!isExplicit && (long)size.Width * size.Height > 14_000_000) return null;
                return await Task.Run(() =>
                {
                    using var pixels = Pixels.FromAvalonia(image);
                    return Clip.Picture(pixels);
                }, token);
            }
        }
        // Never open clipboard file references automatically. F3 can explicitly pin a single local image.
        if (isExplicit && formats.Contains(DataFormat.File))
        {
            var file = await source.TryGetFileAsync().WaitAsync(token) as IStorageFile;
            if (file?.TryGetLocalPath() is { } path && IsImage(path)) return await ImageFileAsync(path, token);
        }
        if (!formats.Contains(DataFormat.Text) || !isExplicit && !settings.CanRememberText) return null;
        var value = await source.TryGetTextAsync().WaitAsync(token);
        if (string.IsNullOrWhiteSpace(value) || value.Length > Clip.MaxTextLength || (!isExplicit && settings.IsPrivateFilterEnabled && ClipPrivacy.LooksSensitive(value))) return null;
        return Clip.Plain(value);
    }

    private static bool IsImage(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif";
    }

    public static async Task<Clip> ImageFileAsync(string path, CancellationToken token)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var bitmap = await Files.OpenAsync(file, token);
        return await Task.Run(() => Clip.Picture(bitmap, token: token), token);
    }

    public async Task<ClipboardWrite> WriteAsync(Clip clip, CancellationToken token)
    {
        await _writeGate.WaitAsync(token);
        Bitmap? bitmap = null;
        try
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            _isWriting = true;
            _generation++;
            var initial = sequence();
            clip = await OriginalAsync(clip, token);
            if (clip is { Png: { } image, PagePreview: null })
            {
                bitmap = await Task.Run(() =>
                {
                    using var pixels = Pixels.Decode(image);
                    return Pixels.ToAvalonia(pixels);
                }, token);
            }
            var transfer = await PublishAsync(clip, bitmap, initial, token);
            // Some backends serve an image lazily to requesting clients. Keep ownership through the next write.
            _ownedBitmap?.Dispose();
            _ownedBitmap = bitmap;
            bitmap = null;
            synchronize?.Invoke();
            _stamp = sequence();
            _lastId = clip.Id;
            var receipt = new ClipboardWrite(++_writes, _stamp, clip, transfer);
            _pageWrite = clip.PagePreview is null ? null : receipt;
            _skipUnstamped = false;
            if (!_isDisposed && !IsPaused && CanRemember(clip))
                History.Remember(clip with { Time = DateTimeOffset.Now });
            return receipt;
        }
        finally
        {
            bitmap?.Dispose();
            _isWriting = false;
            _writeGate.Release();
        }
    }

    private static bool IsBusy(Exception error) => error is IOException or TimeoutException or ExternalException;

    private async Task<IAsyncDataTransfer> PublishAsync(Clip clip, Bitmap? bitmap, long? initial, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (initial.HasValue && sequence() != initial)
                throw new UserNotice(Of("剪贴板已更新，已保留新内容。", "Clipboard changed. The newer content was kept."));
            var data = new DataTransfer();
            var item = new DataTransferItem();
            // Multi-band pages cannot fit in a single native bitmap. Keep the full PNG on the clipboard.
            if (clip.PagePreview is not null && clip.Png is { } png) item.Set(PageFormat, png);
            else if (bitmap is not null) item.SetBitmap(bitmap);
            else item.SetText(clip.Text!);
            data.Add(item);
            try
            {
                // Ownership passes to Avalonia. Use a fresh transfer for each failed acquisition.
                await clipboard.SetDataAsync(data);
                return data;
            }
            catch (Exception error) when (IsBusy(error))
            {
                if (attempt >= 4 || !initial.HasValue)
                    throw new UserNotice(Of("剪贴板被占用，未能复制。请稍后重试。", "Clipboard is busy. Nothing was copied. Try again shortly."));
                await Task.Delay(12 << attempt, token);
            }
        }
    }

    public bool IsCurrent(ClipboardWrite write) => !_isDisposed && !_isWriting && write.Serial == _writes && write.Stamp == sequence();

    private static async Task<bool> HasPageAsync(IAsyncDataTransfer data, Clip clip, CancellationToken token)
    {
        if (!data.Formats.Contains(PageFormat)) return false;
        var bytes = await data.TryGetValueAsync(PageFormat).WaitAsync(token);
        return bytes is not null && bytes.AsSpan().SequenceEqual(clip.Png);
    }

    // An identical transfer is stronger evidence than a counter alone. Avalonia returns the
    // borrowed original on supported desktops. No custom clipboard format or marker is published.
    public async Task<bool> MatchesAsync(ClipboardWrite write, CancellationToken token)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (!IsCurrent(write)) return false;
            try
            {
                try
                {
                    if (ReferenceEquals(await clipboard.TryGetInProcessDataAsync().WaitAsync(token), write.Transfer))
                        return IsCurrent(write) && !isPrivate() && HasSinglePayload(write.Transfer, write.Item);
                }
                catch (Exception error) when (error is NotSupportedException or NotImplementedException)
                {
                    // Some platform adapters expose only the normal clipboard readback path.
                }
                if (!IsCurrent(write)) return false;
                using var data = await clipboard.TryGetDataAsync().WaitAsync(token);
                if (data is not null && IsCurrent(write))
                {
                    // A delayed clipboard can temporarily expose no formats. A concrete
                    // mismatch is always final, even when a platform counter is unavailable.
                    if (isPrivate()) return false;
                    if (data.Formats.Count > 0)
                        return HasSinglePayload(data, write.Item) && await MatchesContentAsync(data, write, token) && !isPrivate();
                    if (write.Stamp is null) return false;
                }
            }
            catch (Exception error) when (IsBusy(error)) { /* Another process is reading the clipboard. */ }
            if (attempt < 4) await Task.Delay(10 << attempt, token);
        }
        return false;
    }

    private static bool HasSinglePayload(IAsyncDataTransfer data, Clip expected)
    {
        // A destination can prefer a file, HTML or another representation over matching text.
        // Check formats before enumerating items: an OLE adapter can materialize files on access.
        var isText = expected.Text is not null;
        foreach (var format in data.Formats)
        {
            if (isText ? format == DataFormat.Text : format == DataFormat.Bitmap) continue;
            if (format.Kind != DataFormatKind.Platform || ClipPrivacy.IsExcludedFormat(format.Identifier)) return false;
            // Avalonia and the OS expose several aliases for one native payload, plus metadata.
            var isCompatible = format.Identifier.ToLowerInvariant() switch
            {
                "timestamp" or "targets" or "multiple" or "save_targets" or "cf_locale" => true,
                "text/plain" or "text/plain;charset=utf-8" or "text/plain; charset=utf-8" or "utf8_string" or "utf16_string" or
                    "string" or "text" or "public.utf8-plain-text" or "public.utf16-plain-text" or "public.plain-text" or
                    "nsstringpboardtype" or "cf_text" or "cf_unicodetext" or "cf_oemtext" => isText,
                "public.png" or "public.tiff" or "image/png" or "image/jpeg" or "image/tiff" or "png" or
                    "cf_bitmap" or "cf_dib" or "cf_dibv5" => !isText,
                _ => false
            };
            if (!isCompatible) return false;
        }
        return data.Items.Count == 1;
    }

    private async Task<bool> MatchesContentAsync(IAsyncDataTransfer data, ClipboardWrite write, CancellationToken token)
    {
        var item = write.Item;
        if (item.PagePreview is not null && await HasPageAsync(data, item, token)) return IsCurrent(write);
        if (item.Text is not null)
        {
            var text = await data.TryGetTextAsync().WaitAsync(token);
            return IsCurrent(write) && text is not null && (text == item.Text ||
                text.Length <= 512_000 && text.ReplaceLineEndings() == item.Text.ReplaceLineEndings());
        }
        var image = await data.TryGetBitmapAsync().WaitAsync(token);
        if (image is null || !IsCurrent(write) || image.PixelSize.Width != item.Width || image.PixelSize.Height != item.Height) return false;
        if (ReferenceEquals(image, _ownedBitmap)) return true;
        var equal = await Task.Run(() =>
        {
            using var actual = Pixels.FromAvalonia(image);
            using var expected = item.Open(22);
            return actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan());
        }, token);
        return equal && IsCurrent(write);
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _timer.Stop();
        _timer.Tick -= Tick;
        _generation++;
        _stop.Cancel();
        await Task.WhenAll(_scan, FavoritesReady);
        _stop.Dispose();
        // A delayed system clipboard request may still retain this bitmap after the mod unloads.
        // It contains no code or references owned by the mod. Release our reference only.
        _ownedBitmap = null;
        _pageWrite = null;
        History.Clear();
        StatusChanged = null;
    }
}

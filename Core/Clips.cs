using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SkiaSharp;

namespace Posyra.Framelet.Core;

internal enum ClipKind { Text, Image, Color }

/// <summary>A clipboard value or a thumbnail of a local favorite. Never points into another app or its files.</summary>
internal sealed record Clip
{
    public const int MaxTextLength = 256_000;

    public required string Id { get; init; }
    public required DateTimeOffset Time { get; init; }
    public required ClipKind Kind { get; init; }
    public string? Text { get; init; }
    public SKColor Color { get; init; }
    public byte[]? Png { get; init; }
    public byte[]? Thumbnail { get; init; }
    public byte[]? PagePreview { get; private init; }
    public bool NeedsOriginal => Kind == ClipKind.Image && Png is null;
    public int Width { get; init; }
    public int Height { get; init; }
    public long Bytes => (Png?.Length ?? 0L) + (Thumbnail?.Length ?? 0L) + (PagePreview?.Length ?? 0L) + (Text?.Length ?? 0L) * 2;
    public string Dimensions => $"{Width} × {Height}";
    public string Preview => Text is { } text ? text[..Math.Min(text.Length, 220)].ReplaceLineEndings(" ").Trim() : Dimensions;

    public static Clip Plain(string text, DateTimeOffset? timestamp = null)
    {
        var isColor = TryColor(text, out var color);
        return new Clip
        {
            Kind = isColor ? ClipKind.Color : ClipKind.Text, Text = text, Color = color,
            Time = timestamp ?? DateTimeOffset.Now, Id = "t" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
        };
    }

    public static Clip Picture(SKBitmap bitmap, DateTimeOffset? timestamp = null, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (PageRender.NeedsBands(bitmap.Width, bitmap.Height))
        {
            using var image = SKImage.FromBitmap(bitmap);
            return FromPage(new(image, new(new(0, 0, image.Width, image.Height), []), default), token, timestamp);
        }
        var png = Pixels.Encode(bitmap);
        if (png.Length > Pixels.MaxBytes) throw new InvalidDataException("Image exceeds the encoded image budget.");
        return Picture(png, PictureId(png), bitmap.Info.Size, bitmap, false, timestamp);
    }

    public static Clip FromPage(PageRender page, CancellationToken token, DateTimeOffset? timestamp = null)
    {
        using var preview = PagePreviewBuffer(page.Size);
        // The clipboard requires one byte array. For a large page use a private
        // spool, avoiding the doubling and final full-size copy of a MemoryStream.
        using Stream encoded = CaptureSurface.PreferMapping(page.Size.Width, page.Size.Height) ? CaptureSurface.Temporary() : new MemoryStream();
        page.WritePng(encoded, token, preview);
        if (encoded.Length > Array.MaxLength) throw new InvalidDataException("The PNG cannot fit in a single clipboard item.");
        return EncodedPage(encoded, page.Size, preview, token, timestamp);
    }

    internal static SKBitmap PagePreviewBuffer(SKSizeI size)
    {
        var ratio = Math.Min(1, Math.Min(4096d / Math.Max(size.Width, size.Height), Math.Sqrt(4194304d / size.Width / size.Height)));
        return Pixels.New(Math.Max(1, (int)Math.Round(size.Width * ratio)), Math.Max(1, (int)Math.Round(size.Height * ratio)));
    }

    // Only consume an exclusive handle to our own finished, flattened PNG. The
    // snapshot cannot be replaced between encoding and remembering the image.
    internal static Clip EncodedPage(Stream encoded, SKSizeI size, SKBitmap preview, CancellationToken token, DateTimeOffset? timestamp = null)
    {
        token.ThrowIfCancellationRequested();
        var png = GC.AllocateUninitializedArray<byte>(checked((int)encoded.Length));
        encoded.Position = 0;
        for (var offset = 0; offset < png.Length;)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(1024 * 1024, png.Length - offset);
            encoded.ReadExactly(png.AsSpan(offset, count));
            offset += count;
        }
        return Picture(png, PictureId(png), size, preview, true, timestamp);
    }

    internal static string PictureId(byte[] png) => "i" + Convert.ToHexString(SHA256.HashData(png));

    // Rebuild only the display buffers. Re-encoding the source pixels would change the clipboard identity.
    internal static Clip FromSavedPng(byte[] png, string id, DateTimeOffset time, CancellationToken token)
    {
        if (!png.AsSpan().StartsWith(PagePng.Signature) || id != PictureId(png)) throw new InvalidDataException();
        if (!PagePng.ReadHeader(png, out var size) || !PageRender.NeedsBands(size.Width, size.Height))
        {
            using var image = Pixels.Decode(png);
            return Picture(png, id, image.Info.Size, image, false, time);
        }
        using var page = PagePng.Open(png, size, token);
        using var preview = PagePreviewBuffer(size);
        new PreviewGrid(size, preview).Add(page, 0, size.Height);
        return Picture(png, id, size, preview, true, time);
    }

    private static Clip Picture(byte[] png, string id, SKSizeI size, SKBitmap display, bool isPage, DateTimeOffset? timestamp)
    {
        using var thumb = Pixels.Shrink(display, 360);
        return new Clip
        {
            Kind = ClipKind.Image, Time = timestamp ?? DateTimeOffset.Now, Width = size.Width, Height = size.Height,
            Id = id, Png = png,
            Thumbnail = Pixels.Encode(thumb), PagePreview = isPage ? Pixels.Encode(display) : null
        };
    }

    public SKBitmap OpenDisplay(int size) => PagePreview is { } preview ? Pixels.Decode(preview) : Open(size);

    public bool Matches(string query, ClipKind? kind)
    {
        if (kind is not null && kind != Kind) return false;
        var term = query.Trim();
        return term.Length == 0 || (Text ?? Dimensions).Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryColor(string text, out SKColor color)
    {
        color = default;
        if (text.Length > 40) return false;
        var input = text.Trim();
        if (input.StartsWith('#') && input.Length is 4 or 7 && input.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0)
            return SKColor.TryParse(input, out color);
        if (!input.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) || !input.EndsWith(')')) return false;
        var rgb = input[4..^1].Split(',', StringSplitOptions.TrimEntries);
        if (rgb.Length != 3 || !byte.TryParse(rgb[0], out var r) || !byte.TryParse(rgb[1], out var g) || !byte.TryParse(rgb[2], out var b)) return false;
        color = new SKColor(r, g, b);
        return true;
    }

    public SKBitmap Open(int size, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (Png is { } image) return PagePreview is null ? Pixels.Decode(image) : PagePng.Open(image, new(Width, Height), token);
        if (NeedsOriginal) throw new InvalidDataException("The saved image must be loaded before use.");
        if (Kind == ClipKind.Color) return ColorCard(Color, size);
        return Note(Text ?? string.Empty, size);
    }

    private static SKBitmap ColorCard(SKColor color, int size)
    {
        var unit = Math.Clamp(size, 18, 42);
        var bitmap = Pixels.New(unit * 16, unit * 9);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(color);
            var foreground = LabelLayout.Contrast(color);
            LabelLayout.Layout(Pixels.Hex(color), unit * 1.9f, canvas, new(unit, unit * 4.2f), foreground, false);
            LabelLayout.Layout(Pixels.Rgb(color), unit * .87f, canvas, new(unit, unit * 6.8f), foreground.WithAlpha(218), false);
        }
        bitmap.SetImmutable();
        return bitmap;
    }

    private static SKBitmap Note(string text, int size)
    {
        var maxColumns = 52;
        var maxRows = 36;
        var buffer = new StringBuilder();
        var columns = 0;
        var row = 1;
        var graphemes = StringInfo.GetTextElementEnumerator(text.ReplaceLineEndings("\n").Replace("\t", "    "));
        while (graphemes.MoveNext())
        {
            var value = graphemes.GetTextElement();
            var width = value[0] > 255 ? 2 : 1;
            if (value == "\n" || columns + width > maxColumns)
            {
                if (++row > maxRows) { buffer.Append('…'); break; }
                buffer.Append('\n');
                columns = 0;
                if (value == "\n") continue;
            }
            buffer.Append(value);
            columns += width;
            if (buffer.Length > 10_000) { buffer.Append('…'); break; }
        }
        var body = buffer.ToString();
        var bounds = LabelLayout.Bounds(default, body, size);
        var padding = Math.Max(16, size);
        var bitmap = Pixels.New(Math.Max(200, bounds.Width + 2 * padding), Math.Max(80, bounds.Height + 2 * padding));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(255, 247, 206));
            using var accent = new SKPaint { Color = new SKColor(239, 180, 55) };
            canvas.DrawRect(SKRect.Create(0, 0, 5, bitmap.Height), accent);
            LabelLayout.Layout(body, size, canvas, new(padding, padding), new SKColor(38, 42, 48), false);
        }
        bitmap.SetImmutable();
        return bitmap;
    }
}

/// <summary>Newest first. Keys are content-based so repeated copies only promote an existing value.</summary>
internal sealed class ClipList
{
    public IReadOnlyList<Clip> Items => _items;
    public long Bytes { get; private set; }
    public int StarCount => _stars.Count;
    public event Action? Changed;

    private readonly List<Clip> _items = [];
    private readonly HashSet<string> _stars = new(StringComparer.Ordinal);

    public bool IsStarred(Clip clip) => _stars.Contains(clip.Id);

    public void Unstar(Clip original)
    {
        if (!_stars.Remove(original.Id)) return;
        var index = _items.FindIndex(current => current.Id == original.Id);
        var current = _items[index];
        Bytes += original.Bytes - current.Bytes;
        _items[index] = original with { Time = current.Time };
        Trim(DateTimeOffset.Now);
        Changed?.Invoke();
    }

    /// <summary>Keep newer copies and their positions if the clipboard changed during the read.</summary>
    public void RestoreFavorites(IEnumerable<Clip> saved)
    {
        var known = _items.Index().ToDictionary(pair => pair.Item.Id, pair => pair.Index, StringComparer.Ordinal);
        var before = StarCount;
        foreach (var clip in saved)
        {
            if (!_stars.Add(clip.Id)) continue;
            // The original is durable before this call. Do not retain every full-size PNG indefinitely.
            var entry = clip.Png is null ? clip : clip with { Png = null };
            if (known.TryGetValue(entry.Id, out var index))
            {
                Bytes -= _items[index].Bytes;
                _items[index] = entry with { Time = _items[index].Time };
            }
            else _items.Add(entry);
            Bytes += entry.Bytes;
        }
        if (StarCount != before) Changed?.Invoke();
    }

    private int _count;
    private long _bytes;
    private TimeSpan _lifetime;

    public void Configure(int count, long bytes, TimeSpan lifetime, DateTimeOffset now)
    {
        _count = Math.Max(0, count);
        _bytes = Math.Max(0, bytes);
        _lifetime = lifetime;
        Prune(now);
    }

    public bool Remember(Clip clip)
    {
        if (_count == 0 || clip.Bytes > _bytes && !IsStarred(clip)) return false;
        var index = _items.FindIndex(i => i.Id == clip.Id);
        if (index >= 0)
        {
            if (IsStarred(clip)) clip = _items[index] with { Time = clip.Time };
            RemoveAt(index, promoted: true);
        }
        _items.Insert(0, clip);
        Bytes += clip.Bytes;
        Trim(clip.Time);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Merge a newest-first archive behind captures that arrived while disk I/O ran.</summary>
    public void RestoreOlder(IEnumerable<Clip> saved, DateTimeOffset now)
    {
        var original = _items.Count;
        var known = _items.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var clip in saved)
        {
            if (_items.Count >= _count) break;
            if (clip.Bytes > _bytes - Bytes || _lifetime > TimeSpan.Zero && now - clip.Time >= _lifetime || !known.Add(clip.Id)) continue;
            _items.Add(clip);
            Bytes += clip.Bytes;
        }
        if (_items.Count != original) Changed?.Invoke();
    }

    public void Prune(DateTimeOffset now)
    {
        var count = _items.Count;
        Trim(now);
        if (count != _items.Count) Changed?.Invoke();
    }

    public void Forget(string id) => RemoveWhere(item => item.Id == id);
    public void Clear() => RemoveWhere(_ => true);

    public void RemoveWhere(Predicate<Clip> predicate)
    {
        var before = _items.Count;
        for (var i = before - 1; i >= 0; i--)
            if (predicate(_items[i])) RemoveAt(i);
        if (before != _items.Count) Changed?.Invoke();
    }

    private void Trim(DateTimeOffset now)
    {
        // Favorites have their own lifetime. Only charge the newest unstarred entries to the rolling budget.
        var remaining = _bytes;
        var slots = _count;
        _items.RemoveAll(item =>
        {
            if (IsStarred(item)) return false;
            if (item.Bytes <= _bytes && (_lifetime <= TimeSpan.Zero || now - item.Time < _lifetime))
            {
                remaining -= item.Bytes;
                if (slots-- > 0 && remaining >= 0) return false;
            }
            Bytes -= item.Bytes;
            return true;
        });
    }

    private void RemoveAt(int index, bool promoted = false)
    {
        if (!promoted) _stars.Remove(_items[index].Id);
        Bytes -= _items[index].Bytes;
        _items.RemoveAt(index);
    }
}

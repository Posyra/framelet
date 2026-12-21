using Posyra.Framelet.Core;

namespace Posyra.Framelet.Services;

/// <summary>Save an existing clipboard item or stream an editor snapshot while its owner is alive.</summary>
internal sealed class SaveImage
{
    private readonly Clip? _item;
    private readonly PageRender? _page;
    public int Width => _item?.Width ?? _page!.Size.Width;
    public int Height => _item?.Height ?? _page!.Size.Height;
    public bool Streams => _page is not null;

    private SaveImage(Clip item) => _item = item;
    public Clip? Recent { get; private set; }
    private readonly long _budget;
    public SaveImage(PageRender page, long historyBudget = 0) => (_page, _budget) = (page, historyBudget);
    public bool KeepPng(SaveFormat format) => _budget > 0 && format == SaveFormat.Png && Streams;
    public static implicit operator SaveImage(Clip item) => new(item);
    public static implicit operator SaveImage(PageRender page) => new(page);

    // A codec-specific bound must never resize a capture or prevent PNG export.
    public bool Supports(SaveFormat format) => format switch
    {
        SaveFormat.Jpeg => Math.Max(Width, Height) <= 65500,
        SaveFormat.Webp => Math.Max(Width, Height) <= 16383,
        _ => true
    };

    public SaveFormat Preferred(SaveFormat format) => Supports(format) ? format : SaveFormat.Png;

    public void Write(Stream output, SaveFormat format, int quality, CancellationToken token)
    {
        Recent = null;
        token.ThrowIfCancellationRequested();
        if (!Supports(format)) throw new UserNotice(Tr.Of("此格式无法容纳整张长图，请选择 PNG。", "Choose PNG to keep the full page at this size."));
        if (format == SaveFormat.Png)
        {
            if (_page is null) output.Write(_item?.Png ?? throw new InvalidDataException("Expected PNG data."));
            else if (!KeepPng(format) || !output.CanRead || !output.CanSeek) _page.WritePng(output, token);
            else
            {
                using var preview = PreviewGrid.CreateBuffer(_page.Size);
                _page.WritePng(output, token, preview);
                // Flush any write error before the optional history readback.
                output.Flush();
                if (output.Length > _budget || output.Length > Array.MaxLength) return;
                try
                {
                    var entry = Clip.EncodedPage(output, _page.Size, preview, token);
                    if (entry.Bytes <= _budget) Recent = entry;
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    // A history error must never delete a completed export.
                }
            }
            return;
        }
        using var bitmap = _page is not null ? _page.Rasterize(token) : _item!.Open(22, token);
        var encoded = Pixels.Encode(bitmap, format == SaveFormat.Jpeg ? OutputFormat.Jpeg : OutputFormat.Webp, quality);
        token.ThrowIfCancellationRequested();
        output.Write(encoded);
    }
}

using System.IO.MemoryMappedFiles;
using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>
/// Trusted capture pixels. The working-set threshold chooses storage, not which
/// images may be captured. External clipboard images still pass through Pixels.Validate.
/// </summary>
internal static class CaptureSurface
{
    private const long ResidentBytes = 64L * 1024 * 1024;
    public static bool PreferMapping(int width, int height) => (long)width * height > ResidentBytes / 4;

    // The matcher inspects one real viewport at a time in a Span<byte>. This
    // representability check never applies to the assembled page or its export.
    public static void ValidateSample(int width, int height)
    {
        if (width < 1 || height < 1 || (long)width * height > int.MaxValue / 4)
            throw new InvalidDataException("Invalid desktop sample layout.");
    }

    public static SKBitmap Sample(SKImage image, Box area, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (area != area.Intersect(new(0, 0, image.Width, image.Height))) throw new InvalidDataException("Invalid screen area.");
        ValidateSample(area.Width, area.Height);
        var result = Create(area.Width, area.Height);
        try
        {
            if (!image.ReadPixels(result.Info, result.GetPixels(), result.RowBytes, area.X, area.Y))
                throw new IOException("Failed to read the screen area.");
            token.ThrowIfCancellationRequested();
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public static SKBitmap Create(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (!PreferMapping(width, height)) return new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var file = Temporary(checked(4L * width * height));
        return Map(file, width, height);
    }

    public static FileStream Temporary(long length = 0)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None,
            BufferSize = 1, Options = FileOptions.DeleteOnClose | FileOptions.RandomAccess,
            PreallocationSize = length
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var file = new FileStream(path, options);
        try
        {
            if (!OperatingSystem.IsWindows()) File.Delete(path);
            if (length > 0) file.SetLength(length);
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    public static SKBitmap Map(FileStream file, int width, int height)
    {
        var stride = checked(width * 4);
        var length = (long)stride * height;
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (length != file.Length) throw new InvalidDataException("Incomplete page backing.");
        using var mapping = MemoryMappedFile.CreateFromFile(file, null, length, MemoryMappedFileAccess.ReadWrite,
            HandleInheritability.None, true);
        var view = mapping.CreateViewAccessor(0, length, MemoryMappedFileAccess.ReadWrite);
        // The file handle closes here. The mapping lives as long as the final SKImage
        // reference, including any pending compositor frame after the editor closes.
        var bitmap = new SKBitmap();
        try
        {
            var address = view.SafeMemoryMappedViewHandle.DangerousGetHandle();
            if (!bitmap.InstallPixels(info, address, stride, static (_, state) => ((MemoryMappedViewAccessor)state).Dispose(), view))
                throw new IOException("Cannot map the capture surface.");
            return bitmap;
        }
        catch { bitmap.Dispose(); view.Dispose(); throw; }
    }

    // Never create a span over an entire mapped image. Native Skia addresses are
    // pointer-sized, while .NET spans, bitmap.ByteCount and several codecs use int.
    public static SKBitmap Rows(SKBitmap source, int top, int count)
    {
        if (top < 0 || count < 1 || count > source.Height - top) throw new ArgumentOutOfRangeException(nameof(top));
        var subset = new SKBitmap();
        if (source.ExtractSubset(subset, new(0, top, source.Width, top + count))) return subset;
        subset.Dispose();
        throw new IOException("Cannot access capture rows.");
    }

    public static int BandHeight(int width) => Math.Clamp(4 * 1024 * 1024 / width, 1, 2048);
}

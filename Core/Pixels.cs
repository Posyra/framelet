using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Posyra.Framelet.Core;

internal enum OutputFormat { Png, Jpeg, Webp }

/// <summary>All durable output starts from a flattened pixel buffer. Encoded inputs and EXIF are never forwarded.</summary>
internal static class Pixels
{
    public const long MaxPixels = 48_000_000;
    public const int MaxEdge = 32_768;
    public const int MaxBytes = 96 * 1024 * 1024;
    public static SKSamplingOptions Smooth => new(SKFilterMode.Linear);
    public static SKSamplingOptions Sharp => new(SKFilterMode.Nearest);

    public static void Validate(int width, int height)
    {
        if (width is < 1 or > MaxEdge || height is < 1 or > MaxEdge || (long)width * height > MaxPixels)
            throw new InvalidDataException("Image exceeds Framelet's pixel budget.");
    }

    public static SKBitmap New(int width, int height)
    {
        Validate(width, height);
        return new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
    }

    public static SKBitmap Decode(byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new InvalidDataException("Empty or oversized source image.");
        using var stream = new MemoryStream(bytes, false);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Unrecognized image.");
        var info = codec.Info;
        Validate(info.Width, info.Height);
        var bitmap = New(info.Width, info.Height);
        try
        {
            if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
                throw new InvalidDataException("Incomplete image.");
            bitmap.SetImmutable();
            var (turns, flip) = codec.EncodedOrigin switch
            {
                SKEncodedOrigin.TopRight => (0, true),
                SKEncodedOrigin.BottomRight => (2, false),
                SKEncodedOrigin.BottomLeft => (2, true),
                SKEncodedOrigin.LeftTop => (1, true),
                SKEncodedOrigin.RightTop => (1, false),
                SKEncodedOrigin.RightBottom => (3, true),
                SKEncodedOrigin.LeftBottom => (3, false),
                _ => (0, false)
            };
            if (turns == 0 && !flip) return bitmap;
            var result = Transform(bitmap, turns, flip, false);
            bitmap.Dispose();
            return result;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public static SKBitmap FromAvalonia(Bitmap bitmap, bool desktop = false)
    {
        var size = bitmap.PixelSize;
        if (desktop) CaptureSurface.ValidateSample(size.Width, size.Height);
        else Validate(size.Width, size.Height);
        if (bitmap.Format == PixelFormat.Bgra8888 && bitmap.AlphaFormat == AlphaFormat.Premul)
        {
            var copy = CaptureSurface.Create(size.Width, size.Height);
            try
            {
                bitmap.CopyPixels(new PixelRect(size), copy.GetPixels(), copy.ByteCount, copy.RowBytes);
                copy.SetImmutable();
                return copy;
            }
            catch
            {
                copy.Dispose();
                throw;
            }
        }
        using var encoded = new MemoryStream();
        bitmap.Save(encoded, PngBitmapEncoderOptions.Default);
        return Decode(encoded.ToArray());
    }

    public static Bitmap ToAvalonia(SKBitmap bitmap)
    {
        if (bitmap.ColorType != SKColorType.Bgra8888 || bitmap.AlphaType != SKAlphaType.Premul)
        {
            using var copy = New(bitmap.Width, bitmap.Height);
            using var canvas = new SKCanvas(copy);
            canvas.DrawBitmap(bitmap, 0, 0, Sharp);
            return ToAvalonia(copy);
        }
        return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, bitmap.GetPixels(),
            new PixelSize(bitmap.Width, bitmap.Height), new Vector(96, 96), bitmap.RowBytes);
    }

    public static SKBitmap Transform(SKBitmap source, int turns, bool flipX, bool flipY, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        turns &= 3;
        var odd = (turns & 1) == 1;
        var target = CaptureSurface.Create(odd ? source.Height : source.Width, odd ? source.Width : source.Height);
        try
        {
            // Keep rotation local to each tile. This preserves single-pixel details
            // even when a rotated strip spans more than a texture or a .NET span.
            const int edge = 1024;
            for (var top = 0; top < source.Height;)
            {
                var height = Math.Min(edge, source.Height - top);
                for (var left = 0; left < source.Width;)
                {
                    token.ThrowIfCancellationRequested();
                    var width = Math.Min(edge, source.Width - left);
                    var (x, y) = turns switch
                    {
                        1 => (source.Height - top - height, left),
                        2 => (source.Width - left - width, source.Height - top - height),
                        3 => (top, source.Width - left - width),
                        _ => (left, top)
                    };
                    var w = odd ? height : width;
                    var h = odd ? width : height;
                    if (flipX) x = target.Width - x - w;
                    if (flipY) y = target.Height - y - h;
                    using var region = new SKBitmap();
                    using var output = new SKBitmap();
                    if (!source.ExtractSubset(region, SKRectI.Create(left, top, width, height)) ||
                        !target.ExtractSubset(output, SKRectI.Create(x, y, w, h))) throw new InvalidDataException("Invalid rotation tile.");
                    using var canvas = new SKCanvas(output);
                    canvas.Clear(SKColors.Transparent);
                    canvas.Translate(w / 2f, h / 2f);
                    canvas.Scale(flipX ? -1 : 1, flipY ? -1 : 1);
                    canvas.RotateDegrees(90 * turns);
                    canvas.DrawBitmap(region, -width / 2f, -height / 2f, Sharp);
                    left += width;
                }
                top += height;
            }
            target.SetImmutable();
            return target;
        }
        catch { target.Dispose(); throw; }
    }

    public static SKBitmap Shrink(SKBitmap source, int maxSide)
    {
        var ratio = Math.Min(1, maxSide / (double)Math.Max(source.Width, source.Height));
        var size = new SKSizeI(Math.Max(1, (int)Math.Round(source.Width * ratio)), Math.Max(1, (int)Math.Round(source.Height * ratio)));
        var result = source.Resize(size, new SKSamplingOptions(SKCubicResampler.Mitchell)) ?? throw new InvalidDataException("Resize failed.");
        result.SetImmutable();
        return result;
    }

    public static byte[] Encode(SKBitmap image, OutputFormat format = OutputFormat.Png, int quality = 94)
    {
        using var background = format == OutputFormat.Jpeg ? CaptureSurface.Create(image.Width, image.Height) : null;
        if (background is not null)
        {
            using var canvas = new SKCanvas(background);
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(image, 0, 0, Sharp);
        }
        var kind = format switch { OutputFormat.Jpeg => SKEncodedImageFormat.Jpeg, OutputFormat.Webp => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        using var data = (background ?? image).Encode(kind, Math.Clamp(quality, 1, 100)) ?? throw new InvalidDataException("Encoding failed.");
        return data.ToArray();
    }

    public static string Hex(SKColor color) => $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
    public static string Rgb(SKColor color) => $"rgb({color.Red}, {color.Green}, {color.Blue})";
}

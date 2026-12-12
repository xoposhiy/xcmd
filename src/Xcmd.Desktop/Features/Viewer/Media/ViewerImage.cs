// @implements image-decoding
using Avalonia.Media.Imaging;
using SkiaSharp;
using Xcmd.Infrastructure.Text;

namespace Xcmd.Desktop.Features.Viewer.Media;

internal sealed record ViewerImage(Bitmap Bitmap, string Description)
{
    public static bool IsSvgPath(string path) => Path.GetExtension(path).Equals(".svg", StringComparison.OrdinalIgnoreCase);

    public static ViewerImage Decode(string path, byte[] bytes) =>
        IsSvgPath(path) && !ViewerText.IsImage(bytes) ? ViewerSvg.Decode(bytes) : DecodeRaster(bytes);

    private static ViewerImage DecodeRaster(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(stream) ?? throw new IOException("This image format is not supported. Try Hex or Open externally.");
        var size = codec.Info;
        if (size.Width <= 0 || size.Height <= 0 || (long)size.Width * size.Height > 40_000_000)
            throw new IOException("Image preview is limited to 40 million pixels. Use Open externally for this image.");
        using var source = new MemoryStream(bytes, writable: false);
        var bitmap = Bitmap.DecodeToWidth(source, Math.Min(size.Width, 4096));
        return new(bitmap, $"{size.Width:N0} × {size.Height:N0} px · {codec.EncodedFormat} · Fit to window · First frame");
    }
}

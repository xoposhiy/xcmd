// @implements image-decoding
using System.Xml;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using Svg;
using Svg.Model;
using Svg.Skia;

namespace Xcmd.Desktop.Features.Viewer.Media;

internal static class ViewerSvg
{
    private const int MaximumBitmapSide = 4096;
    private const int MaximumElementDepth = 128;
    private const string InvalidSvg = "Could not read the SVG. Try Text or Open externally.";

    public static ViewerImage Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        ValidateDocument(stream);
        stream.Position = 0;
        using var svg = new SKSvg();
        svg.Settings.EnableBrokenImagePlaceholders = false;
        var options = new SvgDocumentLoadOptions
        {
            ProcessingMode = SvgProcessingMode.SecureStatic,
            ExternalResources = SvgExternalResourcePolicy.Disabled
        };
        var picture = svg.Load(stream, new SvgParameters(null, null, null, options))
            ?? throw new IOException(InvalidSvg);
        var bounds = picture.CullRect;
        if (!float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) || bounds.Width <= 0 || bounds.Height <= 0)
            throw new IOException("The SVG has no usable dimensions. Try Text or Open externally.");

        return Render(picture, bounds);
    }

    private static void ValidateDocument(Stream stream)
    {
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            reader.MoveToContent();
            if (reader.LocalName != "svg" || reader.NamespaceURI is not ("" or "http://www.w3.org/2000/svg"))
                throw new IOException(InvalidSvg);
            while (reader.Read())
                if (reader.Depth > MaximumElementDepth)
                    throw new IOException("The SVG has too many nested elements. Try Text or Open externally.");
        }
        catch (XmlException failure)
        {
            throw new IOException(InvalidSvg, failure);
        }
    }

    private static ViewerImage Render(SKPicture picture, SKRect bounds)
    {
        var scale = Math.Min(4, MaximumBitmapSide / Math.Max(bounds.Width, bounds.Height));
        var width = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale));
        var height = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale));
        using var pixels = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(pixels))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            canvas.Translate(-bounds.Left, -bounds.Top);
            canvas.DrawPicture(picture);
        }
        var bitmap = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, pixels.GetPixels(),
            new PixelSize(width, height), new Vector(96, 96), pixels.RowBytes);
        return new(bitmap, "SVG · Fit to window");
    }
}

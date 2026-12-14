// @implements file-icons
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Xcmd.Infrastructure.Shell;

namespace Xcmd.Desktop.Features.Panels.Table;

public sealed class FileIconCache(Visual owner) : IDisposable
{
    private readonly Dictionary<string, Task<WriteableBitmap?>> icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task<WriteableBitmap?>> defaults = new(StringComparer.Ordinal);
    private readonly HashSet<Task> bindings = [];
    private readonly List<WriteableBitmap> loaded = [];
    private bool disposed;
    public Task Completion => Task.WhenAll(bindings.ToArray());
    public string? Error
    {
        get; private set;
    }
    private double RenderScaling => TopLevel.GetTopLevel(owner)?.RenderScaling ?? 1;

    public void Bind(Image image, FileRow row) => Bind(image, row.Entry.FullPath, row.Entry.IsDirectory, useFileAttributes: false);

    internal void BindType(Image image, string name, bool directory) => Bind(image, name, directory, useFileAttributes: true);

    private void Bind(Image image, string path, bool directory, bool useFileAttributes)
    {
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        var binding = (path, directory, useFileAttributes, image.DataContext);
        var scale = RenderScaling;
        image.LayoutUpdated += (_, _) =>
        {
            var current = RenderScaling;
            if (scale != current)
            {
                scale = current;
                TrackBinding(image, binding);
            }
            SizeImage(image);
        };
        TrackBinding(image, binding);
    }

    private void TrackBinding(Image image, (string Path, bool Directory, bool UseFileAttributes, object? Context) binding)
    {
        var task = BindAsync(image, binding);
        bindings.Add(task);
        _ = RemoveCompletedAsync(task);
    }

    private async Task RemoveCompletedAsync(Task task)
    {
        await task;
        bindings.Remove(task);
    }

    private async Task BindAsync(Image image, (string Path, bool Directory, bool UseFileAttributes, object? Context) binding)
    {
        if (disposed || !OperatingSystem.IsWindows())
            return;
        var (path, directory, useFileAttributes, dataContext) = binding;
        var extension = Path.GetExtension(path);
        var minimumSize = (int)Math.Ceiling(16 * RenderScaling);
        var pathSpecific = directory || extension.ToLowerInvariant() is ".exe" or ".lnk" or ".ico";
        var identity = useFileAttributes ? (directory ? "folder" : extension) : pathSpecific ? path : extension;
        var key = (useFileAttributes ? "type|" : "") + identity + "|" + minimumSize;
        if (!icons.TryGetValue(key, out var task))
        {
            // Keep path-specific shell icons bounded, but never leave later rows blank.
            if (icons.Count >= 512)
                task = DefaultAsync(directory, minimumSize);
            else
            {
                task = LoadAsync(path, directory, minimumSize, useFileAttributes);
                icons[key] = task;
            }
        }
        var bitmap = await task;
        bitmap ??= await DefaultAsync(directory, minimumSize);
        if (!disposed && bitmap != null && image.DataContext == dataContext && minimumSize == (int)Math.Ceiling(16 * RenderScaling))
        {
            image.Source = bitmap;
            SizeImage(image);
        }
    }

    private static void SizeImage(Image image)
    {
        image.Width = 16;
        image.Height = 16;
    }

    private Task<WriteableBitmap?> DefaultAsync(bool directory, int minimumSize)
    {
        var key = (directory ? "folder|" : "file|") + minimumSize;
        if (!defaults.TryGetValue(key, out var task))
        {
            task = LoadAsync("file", directory, minimumSize, useFileAttributes: true);
            defaults[key] = task;
        }
        return task;
    }

    private async Task<WriteableBitmap?> LoadAsync(string path, bool directory, int minimumSize, bool useFileAttributes)
    {
        try
        {
            var pixels = await Task.Run(() => SystemIcons.Read(path, directory, minimumSize, useFileAttributes));
            if (disposed)
                return null;
            var bitmap = new WriteableBitmap(new PixelSize(pixels.Size, pixels.Size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using var buffer = bitmap.Lock();
            for (var row = 0; row < pixels.Size; row++)
                Marshal.Copy(pixels.Bytes, row * pixels.Size * 4, buffer.Address + row * buffer.RowBytes, pixels.Size * 4);
            loaded.Add(bitmap);
            return bitmap;
        }
        catch (Exception error) { Error = error.Message; return null; }
    }

    public void Dispose()
    {
        disposed = true;
        foreach (var bitmap in loaded)
            bitmap.Dispose();
        loaded.Clear();
        icons.Clear();
        defaults.Clear();
    }
}

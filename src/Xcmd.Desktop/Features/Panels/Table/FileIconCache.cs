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
        var request = CreateIconRequest(binding);
        var bitmap = await LoadIconAsync(request);
        if (!CanApply(image, binding.Context, request.MinimumSize, bitmap))
            return;
        image.Source = bitmap;
        SizeImage(image);
    }

    private IconRequest CreateIconRequest((string Path, bool Directory, bool UseFileAttributes, object? Context) binding)
    {
        var extension = Path.GetExtension(binding.Path);
        var minimumSize = (int)Math.Ceiling(16 * RenderScaling);
        var pathSpecific = binding.Directory || extension.ToLowerInvariant() is ".exe" or ".lnk" or ".ico";
        var identity = binding.UseFileAttributes ? (binding.Directory ? "folder" : extension) : pathSpecific ? binding.Path : extension;
        var key = (binding.UseFileAttributes ? "type|" : "") + identity + "|" + minimumSize;
        return new(binding.Path, binding.Directory, binding.UseFileAttributes, key, minimumSize);
    }

    private async Task<WriteableBitmap?> LoadIconAsync(IconRequest request)
    {
        var bitmap = await CachedIconAsync(request);
        return bitmap ?? await DefaultAsync(request.Directory, request.MinimumSize);
    }

    private Task<WriteableBitmap?> CachedIconAsync(IconRequest request)
    {
        if (icons.TryGetValue(request.Key, out var task))
            return task;

        // Keep path-specific shell icons bounded, but never leave later rows blank.
        if (icons.Count >= 512)
            return DefaultAsync(request.Directory, request.MinimumSize);

        task = LoadAsync(request.Path, request.Directory, request.MinimumSize, request.UseFileAttributes);
        icons[request.Key] = task;
        return task;
    }

    private bool CanApply(Image image, object? dataContext, int minimumSize, WriteableBitmap? bitmap) =>
        !disposed && bitmap != null && image.DataContext == dataContext && minimumSize == (int)Math.Ceiling(16 * RenderScaling);

    private readonly record struct IconRequest(string Path, bool Directory, bool UseFileAttributes, string Key, int MinimumSize);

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

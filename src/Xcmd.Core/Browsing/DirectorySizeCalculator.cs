// @implements measure-folders
namespace Xcmd.Core.Browsing;

public sealed record DirectorySize(long Bytes, long Files, int SkippedLinks, int Errors)
{
    public bool Incomplete => Errors > 0;
}
public sealed record DirectoryMeasurement(string Name, DirectorySize Size, DateTimeOffset MeasuredAt);

public sealed class DirectorySizeCalculator(IFileSystem fileSystem)
{
    public async Task<DirectorySize> CalculateAsync(string root, CancellationToken cancellationToken)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tally = new SizeTally();
        while (pending.TryPop(out var path))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!visited.Add(path))
                continue;
            if (await TryReadAsync(path, cancellationToken) is not { } entries)
            {
                tally.Errors++;
                continue;
            }
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsSubdirectory(entry))
                    pending.Push(entry.FullPath);
                else
                    tally.Add(entry);
            }
        }
        return tally.Size;
    }

    private async Task<IReadOnlyList<FileEntry>?> TryReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await fileSystem.ReadDirectoryAsync(path, cancellationToken);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // Links are counted but not followed.
    private static bool IsSubdirectory(FileEntry entry) => entry.IsDirectory && !entry.IsParent && !entry.IsLink;

    private sealed class SizeTally
    {
        private long bytes;
        private long files;
        private int links;
        public int Errors
        {
            get; set;
        }
        public DirectorySize Size => new(bytes, files, links, Errors);

        public void Add(FileEntry entry)
        {
            if (entry.IsParent)
                return;
            if (entry.IsLink)
            {
                links++;
                return;
            }
            bytes += entry.Size;
            files++;
        }
    }
}

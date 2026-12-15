// @implements browse-archives, archive-access
using SharpCompress.Common;
using Xcmd.Core.Browsing;

namespace Xcmd.Infrastructure.Archives;

internal sealed record ArchiveItem(string Name, bool Directory, long Size, long PackedSize, DateTime Modified, bool Encrypted, bool Link, string Compression);

internal sealed record ArchiveCatalog(string File, long Length, DateTime Modified, string Format, bool Solid, bool Complete, ArchiveItem[] Items, bool Sequential = false, CompressionType? StreamCompression = null)
{
    public ArchiveItem FileItem(string name) =>
        Items.SingleOrDefault(entry => entry.Name == name) ?? throw new FileNotFoundException("The archive entry no longer exists.");

    public IReadOnlyList<FileEntry> ListFolder(string path, string folder, CancellationToken token)
    {
        if (folder.Length > 0 && !HasFolder(folder))
            throw new DirectoryNotFoundException("The archive folder no longer exists.");
        var prefix = folder.Length > 0 ? folder + "/" : "";
        var rows = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Items)
        {
            token.ThrowIfCancellationRequested();
            if (item.Name.StartsWith(prefix, StringComparison.Ordinal) && item.Name.Length > prefix.Length)
                AddChild(rows, path, item, item.Name[prefix.Length..]);
        }
        return rows.Values.ToArray();
    }

    private bool HasFolder(string folder) =>
        Items.Any(item => item.Name == folder && item.Directory || item.Name.StartsWith(folder + "/", StringComparison.Ordinal));

    private static void AddChild(Dictionary<string, FileEntry> rows, string path, ArchiveItem item, string rest)
    {
        var separator = rest.IndexOf('/');
        var name = separator < 0 ? rest : rest[..separator];
        var directory = separator >= 0 || item.Directory;
        var row = new FileEntry(Path.Combine(path, name), name, directory, directory ? 0 : item.Size, item.Modified, IsLink: item.Link);
        if (!rows.TryAdd(name, row) && rows[name].Name != name)
            throw new IOException("This archive contains names that differ only by letter case. They cannot share a Windows panel.");
    }
}

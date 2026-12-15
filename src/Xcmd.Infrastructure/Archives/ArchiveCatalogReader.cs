// @implements browse-archives, archive-access
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;
using Xcmd.Core.Browsing;

namespace Xcmd.Infrastructure.Archives;

internal static class ArchiveCatalogReader
{
    private const int MaximumEntries = 100_000;

    public static ArchiveCatalog Read(ArchiveInput input, string physical, FileInfo info, CancellationToken token)
    {
        IArchive archive;
        try
        {
            archive = ArchiveFactory.OpenArchive(input, new ReaderOptions { LeaveStreamOpen = true });
        }
        catch (ArchiveOperationException)
        {
            input.Position = 0;
            return ReadWithoutIndex(input, physical, info, token);
        }
        using (archive)
            return new(physical, info.Length, info.LastWriteTimeUtc, archive.Type.ToString(), archive.IsSolid, archive.IsComplete, Collect(archive.Entries, physical, token));
    }

    private static ArchiveCatalog ReadWithoutIndex(ArchiveInput input, string physical, FileInfo info, CancellationToken token)
    {
        try
        {
            using var reader = ReaderFactory.OpenReader(input, new ReaderOptions { LeaveStreamOpen = true });
            var items = Collect(SequentialEntries(reader), physical, token);
            return new(physical, info.Length, info.LastWriteTimeUtc, reader.Type.ToString(), false, true, items, true);
        }
        catch (InvalidFormatException) when (ArchiveCompression.Detect(input) is { } compression)
        {
            var size = ArchiveCompression.Measure(input, compression, token);
            var item = new ArchiveItem(ArchiveEntryName.From(null, physical), false, size, info.Length, info.LastWriteTimeUtc, false, false, compression.ToString());
            return new(physical, info.Length, info.LastWriteTimeUtc, compression + " stream", false, true, [item], StreamCompression: compression);
        }
    }

    private static IEnumerable<IEntry> SequentialEntries(IReader reader)
    {
        while (reader.MoveToNextEntry())
            yield return reader.Entry;
    }

    private static ArchiveItem[] Collect(IEnumerable<IEntry> entries, string file, CancellationToken token)
    {
        var items = new List<ArchiveItem>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (items.Count >= MaximumEntries)
                throw new IOException("Archive browsing is limited to 100,000 entries.");
            var name = ArchiveEntryName.From(entry.Key, file);
            if (name.Length == 0)
                continue;
            if (!names.Add(name))
                throw new IOException("The archive contains duplicate entry paths.");
            items.Add(new(name, entry.IsDirectory, entry.Size, entry.CompressedSize, entry.LastModifiedTime?.ToUniversalTime() ?? DateTime.MinValue,
                entry.IsEncrypted, entry.LinkTarget != null, entry.CompressionType.ToString()));
        }
        return items.ToArray();
    }
}

internal static class ArchiveEntryName
{
    public static string From(string? key, string file) => Safe(string.IsNullOrEmpty(key) ? Path.GetFileNameWithoutExtension(file) : key);

    private static string Safe(string? key)
    {
        var name = (key ?? "").Replace('\\', '/').TrimEnd('/');
        while (name.StartsWith("./", StringComparison.Ordinal))
            name = name[2..];
        if (name == ".")
            return "";
        if (name.StartsWith('/') || name.Split('/').Any(part => part == ".." || part.Length == 0 || PanelRules.ValidateName(part) != null) && name.Length > 0)
            throw new IOException("The archive contains an unsafe or unsupported entry path.");
        return name;
    }
}

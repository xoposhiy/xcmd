// @implements extract-entries, inspect-archives, archive-access
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace Xcmd.Infrastructure.Archives;

internal sealed record ArchiveExtraction(string Destination, bool Replace, long SizeLimit, IProgress<long>? Progress)
{
    private const long PreviewLimit = 256 * 1024 * 1024;

    public static ArchiveExtraction Copy(string destination, bool replace, IProgress<long> progress) => new(destination, replace, long.MaxValue, progress);

    public static ArchiveExtraction Preview(string destination) => new(destination, false, PreviewLimit, null);
}

internal sealed class ArchiveEntryWriter(ArchiveCatalog catalog, string name, CancellationToken token)
{
    private const int BufferSize = 131072;
    private static readonly ReaderOptions Options = new() { LeaveStreamOpen = true };

    public long Write(ArchiveExtraction extraction)
    {
        var item = catalog.FileItem(name);
        RequireReadable(item, extraction.SizeLimit);
        var temporary = Path.Combine(Path.GetDirectoryName(extraction.Destination)!, ".xcmd-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var total = CopyToFile(temporary, extraction);
            token.ThrowIfCancellationRequested();
            if (item.Size >= 0 && total != item.Size)
                throw new IOException("The archive entry is incomplete.");
            Commit(item, temporary, extraction);
            return total;
        }
        catch (Exception error) when (ArchiveErrors.IsArchiveError(error)) { throw new IOException("Could not extract this archive entry. " + error.Message, error); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void RequireReadable(ArchiveItem item, long sizeLimit)
    {
        if (item.Directory || item.Link)
            throw new IOException("Archive folders and links cannot be opened as files.");
        if (item.Encrypted)
            throw new IOException("This entry is encrypted. Extract it with an archive tool that accepts a password.");
        if (item.Size > sizeLimit)
            throw new IOException("Archive preview is limited to 256 MiB per file. Copy the file out with F5 first.");
    }

    private long CopyToFile(string temporary, ArchiveExtraction extraction)
    {
        using var input = new ArchiveInput(catalog.File, token);
        using var archive = catalog.Sequential || catalog.StreamCompression != null ? null : ArchiveFactory.OpenArchive(input, Options);
        using var reader = catalog.Sequential ? ReaderFactory.OpenReader(input, Options) : null;
        using var data = OpenEntry(input, archive, reader);
        using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        return CopyWithinLimit(data, output, extraction);
    }

    private Stream OpenEntry(ArchiveInput input, IArchive? archive, IReader? reader)
    {
        if (catalog.StreamCompression is { } compression)
            return ArchiveCompression.Open(input, compression);
        if (reader != null)
            return FindStream(reader);
        return archive!.Entries.Single(entry => ArchiveEntryName.From(entry.Key, catalog.File) == name).OpenEntryStream();
    }

    private Stream FindStream(IReader reader)
    {
        while (reader.MoveToNextEntry())
        {
            token.ThrowIfCancellationRequested();
            if (ArchiveEntryName.From(reader.Entry.Key, catalog.File) == name)
                return reader.OpenEntryStream();
        }
        throw new FileNotFoundException("The archive entry no longer exists.");
    }

    private long CopyWithinLimit(Stream data, Stream output, ArchiveExtraction extraction)
    {
        var buffer = new byte[BufferSize];
        long total = 0;
        int count;
        while ((count = data.Read(buffer)) != 0)
        {
            token.ThrowIfCancellationRequested();
            total += count;
            if (total > extraction.SizeLimit)
                throw new IOException("The decompressed file exceeds the preview limit.");
            output.Write(buffer, 0, count);
            extraction.Progress?.Report(total);
        }
        return total;
    }

    private static void Commit(ArchiveItem item, string temporary, ArchiveExtraction extraction)
    {
        if (item.Modified.Year >= 1601)
            File.SetLastWriteTimeUtc(temporary, item.Modified.ToUniversalTime());
        if (File.Exists(extraction.Destination) && File.GetAttributes(extraction.Destination).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The destination is a link.");
        File.Move(temporary, extraction.Destination, extraction.Replace);
    }
}

internal static class ArchiveErrors
{
    public static bool IsArchiveError(Exception error) => error is InvalidOperationException or NotSupportedException or ArgumentException or SharpCompressException or System.Security.Cryptography.CryptographicException;
}

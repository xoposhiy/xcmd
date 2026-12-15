// @implements browse-archives, inspect-archives, extract-entries, archive-access
using System.Text;
using SharpCompress.Archives;
using SharpCompress.Common;
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;

namespace Xcmd.Infrastructure.Archives;

public sealed class ArchiveContents(string? cacheDirectory = null) : IArchiveContents
{
    private readonly string temporaryRoot = Path.Combine(cacheDirectory ?? Path.Combine(Path.GetTempPath(), "Xcmd"), "archives-" + Guid.NewGuid().ToString("N"));
    private readonly object gate = new();
    private readonly Dictionary<string, ArchiveCatalog> catalogs = new(StringComparer.Ordinal);
    private readonly Dictionary<(ArchiveCatalog Catalog, string Name), string> extracted = [];
    private readonly Dictionary<ArchiveCatalog, string> reports = [];

    public Task<IReadOnlyList<FileEntry>> ReadDirectoryAsync(string path, CancellationToken token) =>
        Work(() => Get(ArchivePath.Source(path), token).ListFolder(path, ArchivePath.EntryName(path), token), token);

    public Task<string> MaterializeAsync(string path, CancellationToken token) => Work(() => Materialize(path, token), token);

    public Task<ViewerSource> ViewerSourceAsync(string path, CancellationToken token) => Work(() =>
    {
        var physical = Materialize(path, token);
        if (!IsArchive(physical, path, token) && !ArchivePath.OpensOnEnter(path))
            return new ViewerSource(physical);
        var catalog = Get(path, token);
        if (!reports.TryGetValue(catalog, out var report))
        {
            report = TemporaryFile("archive-info.txt");
            File.WriteAllText(report, ArchiveReport.Format(path, catalog), new UTF8Encoding(false));
            reports[catalog] = report;
        }
        return new ViewerSource(report, true);
    }, token);

    public Task<long> ExtractAsync(string source, string destination, bool replace, IProgress<long> progress, CancellationToken token) => Task.Run(() =>
    {
        ArchivePath.RequireWritable(destination);
        ArchiveCatalog catalog;
        lock (gate)
            catalog = Get(ArchivePath.Source(source), token);
        return new ArchiveEntryWriter(catalog, ArchivePath.EntryName(source), token).Write(ArchiveExtraction.Copy(destination, replace, progress));
    }, token);

    private Task<T> Work<T>(Func<T> action, CancellationToken token) => Task.Run(() =>
    {
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            return action();
        }
    }, token);

    private bool IsArchive(string physical, string path, CancellationToken token)
    {
        using var input = new ArchiveInput(physical, token);
        try
        {
            return HasArchiveContent(input, path);
        }
        catch (Exception error) when (ArchiveErrors.IsArchiveError(error))
        {
            return false;
        }
    }

    private bool HasArchiveContent(ArchiveInput input, string path)
    {
        if (!ArchiveFactory.IsArchive(input, out var type))
            return ArchiveCompression.Detect(input) != null;
        if (type != ArchiveType.Tar || ArchivePath.OpensOnEnter(path) || catalogs.ContainsKey(path))
            return true;
        // Empty TAR headers are all zero, which is also common in ordinary binary files.
        input.Position = 0;
        Span<byte> header = stackalloc byte[512];
        var count = input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        return header[..count].ContainsAnyExcept((byte)0);
    }

    private ArchiveCatalog Get(string path, CancellationToken token)
    {
        var physical = Materialize(path, token);
        var info = new FileInfo(physical);
        if (catalogs.TryGetValue(path, out var existing) && existing.File == physical && existing.Length == info.Length && existing.Modified == info.LastWriteTimeUtc)
            return existing;
        try
        {
            using var input = new ArchiveInput(physical, token);
            var result = ArchiveCatalogReader.Read(input, physical, info, token);
            catalogs[path] = result;
            return result;
        }
        catch (Exception error) when (ArchiveErrors.IsArchiveError(error))
        {
            throw new IOException("Could not read this archive. It may be damaged, encrypted, or unsupported. " + error.Message, error);
        }
    }

    private string Materialize(string path, CancellationToken token)
    {
        if (!ArchivePath.IsEntry(path))
            return path;
        if (path.Count(character => character == '|') > 8)
            throw new IOException("Nested archives are limited to eight levels.");
        var catalog = Get(ArchivePath.Source(path), token);
        var name = ArchivePath.EntryName(path);
        if (extracted.TryGetValue((catalog, name), out var cached))
            return cached;
        var target = TemporaryFile(Path.GetFileName(name));
        new ArchiveEntryWriter(catalog, name, token).Write(ArchiveExtraction.Preview(target));
        extracted[(catalog, name)] = target;
        return target;
    }

    private string TemporaryFile(string name)
    {
        var directory = Path.Combine(temporaryRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, name);
    }

    public void Dispose()
    {
        lock (gate)
        {
            try
            {
                if (Directory.Exists(temporaryRoot))
                    Directory.Delete(temporaryRoot, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

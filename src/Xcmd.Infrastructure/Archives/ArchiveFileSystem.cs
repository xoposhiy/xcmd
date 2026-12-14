// @implements archive-access

using Xcmd.Core.Browsing;
using Xcmd.Core.Transfers;
using Xcmd.Infrastructure.LocalFiles;

namespace Xcmd.Infrastructure.Archives;

public sealed class ArchiveFileSystem(IFileSystem fileSystem, IArchiveContents archives) : IFileSystem, IFileOperationStore
{
    private readonly IFileOperationStore operations = fileSystem as IFileOperationStore ?? new LocalFileOperations(fileSystem);

    public Task<IReadOnlyList<FileEntry>> ReadDirectoryAsync(string path, CancellationToken cancellationToken) =>
        ArchivePath.IsEntry(path) ? archives.ReadDirectoryAsync(path, cancellationToken) : fileSystem.ReadDirectoryAsync(path, cancellationToken);

    public async Task<FileEntry?> InspectAsync(string path, CancellationToken cancellationToken)
    {
        if (!ArchivePath.IsEntry(path))
            return await operations.InspectAsync(path, cancellationToken);
        if (ArchivePath.EntryName(path).Length == 0)
        {
            await ReadDirectoryAsync(path, cancellationToken);
            return new(path, Path.GetFileName(ArchivePath.Source(path)), true, 0, DateTime.MinValue);
        }
        var entries = await ReadDirectoryAsync(ArchivePath.Parent(path)!, cancellationToken);
        return entries.FirstOrDefault(entry => entry.FullPath == path);
    }

    public Task RenameAsync(FileEntry entry, string newName)
    {
        ArchivePath.RequireWritable(entry.FullPath);
        return fileSystem.RenameAsync(entry, newName);
    }

    public Task CreateDirectoryAsync(string parent, string name)
    {
        ArchivePath.RequireWritable(parent);
        return fileSystem.CreateDirectoryAsync(parent, name);
    }

    public Task<bool> AreIdenticalAsync(FileEntry source, FileEntry destination, CancellationToken cancellationToken) =>
        ArchivePath.IsEntry(source.FullPath) ? Task.FromResult(false) : operations.AreIdenticalAsync(source, destination, cancellationToken);

    public Task CreateFolderAsync(string path, CancellationToken cancellationToken)
    {
        ArchivePath.RequireWritable(path);
        return operations.CreateFolderAsync(path, cancellationToken);
    }

    public async Task ValidateDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        var current = path;
        while (ArchivePath.IsEntry(current))
        {
            FileOperationRules.ValidateDirectory(await InspectAsync(current, cancellationToken));
            current = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(current))
                ?? throw new IOException("The source directory is unavailable.");
        }
        await operations.ValidateDirectoryAsync(current, cancellationToken);
    }

    public Task<long> CopyAsync(string source, string destination, bool replace, IProgress<long> progress, CancellationToken cancellationToken)
    {
        ArchivePath.RequireWritable(destination);
        return ArchivePath.IsEntry(source) ? archives.ExtractAsync(source, destination, replace, progress, cancellationToken)
            : operations.CopyAsync(source, destination, replace, progress, cancellationToken);
    }

    public Task<bool> TryMoveAsync(FileEntry source, string destination, bool replace, CancellationToken cancellationToken)
    {
        ArchivePath.RequireWritable(source.FullPath);
        ArchivePath.RequireWritable(destination);
        return operations.TryMoveAsync(source, destination, replace, cancellationToken);
    }

    public Task RemoveAsync(FileEntry entry, bool recycle, CancellationToken cancellationToken)
    {
        ArchivePath.RequireWritable(entry.FullPath);
        return operations.RemoveAsync(entry, recycle, cancellationToken);
    }

    public Task CopyMetadataAsync(string source, string destination, CancellationToken cancellationToken) =>
        ArchivePath.IsEntry(source) ? Task.CompletedTask : operations.CopyMetadataAsync(source, destination, cancellationToken);

    public Task<long> CreateZipAsync(FileEntry[] sources, string destination, IProgress<long> progress, CancellationToken cancellationToken)
    {
        ArchivePath.RequireWritable(destination);
        foreach (var source in sources)
            ArchivePath.RequireWritable(source.FullPath);
        return operations.CreateZipAsync(sources, destination, progress, cancellationToken);
    }
}

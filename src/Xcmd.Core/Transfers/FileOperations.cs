// @implements clipboard-transfer, queue-operations, recover-operations, resolve-conflicts, file-system-access
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public enum FileOperationKind
{
    Copy, Move, Recycle, Delete, CreateZip
}
public enum FileOperationState
{
    Queued, Counting, Running, WaitingForConflict, WaitingForError, Cancelling, Completed, CompletedWithSkippedItems, CompletedWithErrors, Cancelled, Failed
}
public enum FileOutcomeKind
{
    Completed, Skipped, Failed, Partial, Cancelled, NotStarted
}
public enum ConflictAction
{
    Skip, Rename, Replace, Cancel
}

public sealed record FileOperationRequest(FileOperationKind Kind, FileEntry[] Sources, string? Destination = null, string? NewName = null);
public sealed record FileOutcome(string Source, string? Destination, FileOutcomeKind Kind, string? Message = null, bool IsDirectory = false);
public sealed record FileConflict(FileEntry Source, FileEntry Destination);
public sealed record ConflictDecision(ConflictAction Action, string? NewName = null, bool ApplyToAll = false);
public enum FileErrorAction
{
    Retry, Skip, SkipAll, Cancel
}
public sealed record FileOperationError(FileEntry Source, string? Destination, string Message)
{
    public FileUser[] Users { get; init; } = [];
    public bool AccessDenied
    {
        get; init;
    }

    public static FileOperationError FromException(FileEntry source, string? destination, Exception error) =>
        new(source, destination, error.Message)
        {
            Users = (error as FileInUseException)?.Users ?? [],
            AccessDenied = IsAccessDenied(error)
        };

    public static bool IsAccessDenied(Exception error) => error is UnauthorizedAccessException || error.HResult == unchecked((int)0x80070005);
}

public static class FileOperationNames
{
    public static string CopyName(FileEntry entry, int number = 1)
    {
        var extension = entry.IsDirectory || entry.Name.LastIndexOf('.') <= 0 ? "" : Path.GetExtension(entry.Name);
        var stem = entry.Name[..(entry.Name.Length - extension.Length)];
        return stem + (number == 1 ? " (copy)" : $" (copy {number})") + extension;
    }
}

public interface IFileOperationStore
{
    Task<FileEntry?> InspectAsync(string path, CancellationToken cancellationToken);
    async Task ValidateDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(current)))
        {
            FileOperationRules.ValidateDirectory(await InspectAsync(current, cancellationToken));
        }
    }
    Task<IReadOnlyList<FileEntry>> ReadDirectoryAsync(string path, CancellationToken cancellationToken);
    Task<bool> AreIdenticalAsync(FileEntry source, FileEntry destination, CancellationToken cancellationToken);
    Task CreateFolderAsync(string path, CancellationToken cancellationToken);
    Task<long> CopyAsync(string source, string destination, bool replace, IProgress<long> progress, CancellationToken cancellationToken);
    Task<bool> TryMoveAsync(FileEntry source, string destination, bool replace, CancellationToken cancellationToken);
    Task RemoveAsync(FileEntry entry, bool recycle, CancellationToken cancellationToken);
    Task CopyMetadataAsync(string source, string destination, CancellationToken cancellationToken) => Task.CompletedTask;
    Task<long> CreateZipAsync(FileEntry[] sources, string destination, IProgress<long> progress, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Creating ZIP archives is unavailable in this location.");
}

public sealed record OperationWork(long Files, long Bytes);

public sealed class FileOperationJob(int id, FileOperationRequest request)
{
    private readonly CancellationTokenSource cancellation = new();
    private readonly Dictionary<string, OperationWork> countedWork = new(StringComparer.OrdinalIgnoreCase);
    public int Id { get; } = id;
    public FileOperationRequest Request { get; } = request;
    public FileOperationState State { get; internal set; } = FileOperationState.Queued;
    public string? CurrentPath
    {
        get; internal set;
    }
    public long BytesTransferred
    {
        get; internal set;
    }
    public long TotalFiles
    {
        get; internal set;
    }
    public long TotalBytes
    {
        get; internal set;
    }
    public long ProcessedFiles
    {
        get; private set;
    }
    public long ProcessedBytes
    {
        get; private set;
    }
    public long CompletedFiles
    {
        get; private set;
    }
    public long SkippedFiles
    {
        get; private set;
    }
    public long FailedEntries
    {
        get; private set;
    }
    public long CurrentFileBytes
    {
        get; internal set;
    }
    public bool TotalsComplete { get; internal set; } = true;
    public List<FileOutcome> Outcomes { get; } = [];
    public bool IsFinished => State is FileOperationState.Completed or FileOperationState.CompletedWithSkippedItems or FileOperationState.CompletedWithErrors or FileOperationState.Cancelled or FileOperationState.Failed;
    public CancellationToken Token => cancellation.Token;
    internal void Cancel()
    {
        if (!IsFinished)
        {
            State = FileOperationState.Cancelling;
            cancellation.Cancel();
        }
    }
    internal void DisposeCancellation() => cancellation.Dispose();

    internal void RecordDirectoryWork(string path, OperationWork work) => countedWork[path] = work;

    // Records the outcome of an entry whose children have their own outcomes. A directory adds no counted work.
    internal void Record(FileEntry source, string? destination, FileOutcomeKind kind, string? message = null) =>
        Record(new(source.FullPath, destination, kind, message, source.IsDirectory), source.IsDirectory ? new(0, 0) : FileWork(source));

    // Records the outcome of an entry together with all entries inside it.
    internal void RecordTree(FileEntry source, string? destination, FileOutcomeKind kind, string? message = null) =>
        Record(new(source.FullPath, destination, kind, message, source.IsDirectory),
            source.IsDirectory ? countedWork.GetValueOrDefault(source.FullPath, new(0, 0)) : FileWork(source));

    private static OperationWork FileWork(FileEntry file) => new(1, file.IsLink ? 0 : file.Size);

    private void Record(FileOutcome outcome, OperationWork work)
    {
        var kind = outcome.Kind;
        Outcomes.Add(outcome);
        if (kind == FileOutcomeKind.Failed)
            FailedEntries++;
        if (kind is not (FileOutcomeKind.Completed or FileOutcomeKind.Skipped or FileOutcomeKind.Failed))
            return;
        ProcessedFiles += work.Files;
        ProcessedBytes += work.Bytes;
        TotalFiles = Math.Max(TotalFiles, ProcessedFiles);
        TotalBytes = Math.Max(TotalBytes, ProcessedBytes);
        if (kind == FileOutcomeKind.Completed)
            CompletedFiles += work.Files;
        if (kind == FileOutcomeKind.Skipped)
            SkippedFiles += work.Files;
        CurrentFileBytes = 0;
    }
}

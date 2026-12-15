// @implements recover-operations, transfer-entries, delete-entries
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public sealed partial class FileOperationRunner(IFileOperationStore store, Func<FileConflict, CancellationToken, Task<ConflictDecision>> resolveConflict,
    Func<FileOperationError, CancellationToken, Task<FileErrorAction>>? resolveError = null)
{
    public async Task RunAsync(FileOperationJob job, Action changed)
    {
        var run = new Run(store, resolveConflict, resolveError, job, changed);
        await run.ExecuteAsync();
    }

    // One run of a job. The partial files hold the steps of transfers, deletions and archive creation.
    private sealed partial class Run(IFileOperationStore store, Func<FileConflict, CancellationToken, Task<ConflictDecision>> resolveConflict,
        Func<FileOperationError, CancellationToken, Task<FileErrorAction>>? resolveError, FileOperationJob job, Action changed)
    {
        private readonly HashSet<Type> skippedErrors = [];
        private int currentSource;
        private CancellationToken Token => job.Token;

        public async Task ExecuteAsync()
        {
            SetState(FileOperationState.Counting);
            try
            {
                FileOperationRules.ValidateRequest(job.Request);
                await FileOperationInventory.CountAsync(job, store, changed);
                Token.ThrowIfCancellationRequested();
                SetState(FileOperationState.Running);
                if (job.Request.Kind == FileOperationKind.CreateZip)
                    await CreateZipAsync();
                else
                    await ProcessSourcesAsync();
                Token.ThrowIfCancellationRequested();
                job.State = CompletedState();
            }
            catch (OperationCanceledException) when (Token.IsCancellationRequested)
            {
                RecordCancellation();
            }
            changed();
        }

        private async Task ProcessSourcesAsync()
        {
            for (; currentSource < job.Request.Sources.Length; currentSource++)
            {
                Token.ThrowIfCancellationRequested();
                var source = job.Request.Sources[currentSource];
                var destination = job.Request.Destination == null ? null : Path.Combine(job.Request.Destination, job.Request.NewName ?? source.Name);
                await AttemptAsync(source, destination);
            }
        }

        private FileOperationState CompletedState() =>
            job.FailedEntries > 0 ? FileOperationState.CompletedWithErrors
            : job.Outcomes.Any(result => result.Kind == FileOutcomeKind.Partial) ? FileOperationState.CompletedWithSkippedItems
            : FileOperationState.Completed;

        private void RecordCancellation()
        {
            job.State = FileOperationState.Cancelled;
            job.Outcomes.Add(new(job.CurrentPath ?? "", null, FileOutcomeKind.Cancelled, "Completed changes remain. The current item may be partial."));
            job.Outcomes.AddRange(job.Request.Sources.Skip(currentSource + 1).Select(entry => new FileOutcome(entry.FullPath, null, FileOutcomeKind.NotStarted)));
        }

        private void SetState(FileOperationState state)
        {
            job.State = state;
            changed();
        }

        private static bool IsEntryError(Exception error) =>
            error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

        private async Task<bool> AttemptAsync(FileEntry source, string? destination)
        {
            while (true)
            {
                try
                {
                    return await AttemptOnceAsync(source, destination);
                }
                catch (Exception error) when (IsEntryError(error))
                {
                    Token.ThrowIfCancellationRequested();
                    var action = await DecideErrorAsync(source, destination, error);
                    if (action == FileErrorAction.Retry)
                        continue;
                    job.Record(source, destination, FileOutcomeKind.Failed, error.Message);
                    changed();
                    return false;
                }
            }
        }

        private async Task<FileErrorAction> DecideErrorAsync(FileEntry source, string? destination, Exception error)
        {
            if (resolveError == null || skippedErrors.Contains(error.GetType()))
                return FileErrorAction.Skip;
            SetState(FileOperationState.WaitingForError);
            var action = await resolveError(FileOperationError.FromException(source, destination, error), Token);
            if (action == FileErrorAction.Cancel)
                job.Cancel();
            Token.ThrowIfCancellationRequested();
            if (action == FileErrorAction.SkipAll)
                skippedErrors.Add(error.GetType());
            SetState(FileOperationState.Running);
            return action;
        }

        private async Task<bool> AttemptOnceAsync(FileEntry source, string? destination)
        {
            Token.ThrowIfCancellationRequested();
            job.CurrentPath = source.FullPath;
            job.CurrentFileBytes = 0;
            changed();
            var current = await store.InspectAsync(source.FullPath, Token) ?? throw new IOException("The source no longer exists.");
            await CheckParentsAsync(Path.GetDirectoryName(source.FullPath)!);
            if (job.Request.Kind is FileOperationKind.Recycle or FileOperationKind.Delete)
                return await RemoveAsync(current);
            if (destination == null)
                throw new ArgumentException("Choose a destination directory.");
            FileOperationRules.ValidateTarget(current, destination);
            if (current.IsLink)
                throw new IOException("Copying and moving links is not supported. The link was left unchanged.");
            await CheckParentsAsync(Path.GetDirectoryName(destination)!);
            return await TransferAsync(current, destination);
        }

        private Task CheckParentsAsync(string path) => store.ValidateDirectoryAsync(path, Token);

        // The source and everything inside it reached the destination.
        private void Complete(FileEntry source, string destination)
        {
            job.RecordTree(source, destination, FileOutcomeKind.Completed);
            changed();
        }
    }
}

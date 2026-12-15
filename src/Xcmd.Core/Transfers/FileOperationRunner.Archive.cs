// @implements create-archive

namespace Xcmd.Core.Transfers;

public sealed partial class FileOperationRunner
{
    private sealed partial class Run
    {
        private async Task CreateZipAsync()
        {
            var destination = Path.Combine(job.Request.Destination!, job.Request.NewName!);
            await CheckParentsAsync(job.Request.Destination!);
            while (true)
            {
                var progress = new TransferProgress(job, changed, destination, before: 0);
                try
                {
                    job.CurrentPath = destination;
                    job.BytesTransferred = await store.CreateZipAsync(job.Request.Sources, destination, progress.Reporter, Token);
                    foreach (var source in job.Request.Sources)
                        Complete(source, destination);
                    return;
                }
                catch (Exception error) when (IsEntryError(error))
                {
                    progress.Undo();
                    Token.ThrowIfCancellationRequested();
                    if (await DecideErrorAsync(job.Request.Sources[0], destination, error) == FileErrorAction.Retry)
                        continue;
                    foreach (var source in job.Request.Sources)
                        job.RecordTree(source, destination, FileOutcomeKind.Failed, error.Message);
                    return;
                }
                finally { progress.Stop(); }
            }
        }
    }
}

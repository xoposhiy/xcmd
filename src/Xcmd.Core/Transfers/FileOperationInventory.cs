// @implements queue-operations, file-system-access
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public static class FileOperationInventory
{
    public static async Task CountAsync(FileOperationJob job, IFileOperationStore store, Action changed)
    {
        var counter = new Counter(job, store, changed);
        foreach (var source in job.Request.Sources)
        {
            job.Token.ThrowIfCancellationRequested();
            try
            {
                var current = await store.InspectAsync(source.FullPath, job.Token);
                if (current == null)
                {
                    job.TotalsComplete = false;
                    continue;
                }
                await counter.CountEntryAsync(current);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                job.TotalsComplete = false;
            }
        }
    }

    private sealed class Counter(FileOperationJob job, IFileOperationStore store, Action changed)
    {
        public async Task<OperationWork> CountEntryAsync(FileEntry entry)
        {
            job.Token.ThrowIfCancellationRequested();
            job.CurrentPath = entry.FullPath;
            return entry.IsDirectory ? await CountDirectoryAsync(entry) : await CountFileAsync(entry);
        }

        private async Task<OperationWork> CountFileAsync(FileEntry entry)
        {
            var file = new OperationWork(1, entry.IsLink ? 0 : entry.Size);
            job.TotalFiles++;
            job.TotalBytes += file.Bytes;
            if (job.TotalFiles % 256 == 0)
            {
                changed();
                await Task.Yield();
            }
            return file;
        }

        // A link to a directory counts as an empty directory, because operations do not follow links.
        private async Task<OperationWork> CountDirectoryAsync(FileEntry entry)
        {
            var total = entry.IsLink ? new OperationWork(0, 0) : await CountChildrenAsync(entry);
            job.RecordDirectoryWork(entry.FullPath, total);
            changed();
            return total;
        }

        private async Task<OperationWork> CountChildrenAsync(FileEntry directory)
        {
            long files = 0, bytes = 0;
            try
            {
                foreach (var child in await store.ReadDirectoryAsync(directory.FullPath, job.Token))
                {
                    var work = await CountEntryAsync(child);
                    files += work.Files;
                    bytes += work.Bytes;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                job.TotalsComplete = false;
            }
            return new(files, bytes);
        }
    }
}

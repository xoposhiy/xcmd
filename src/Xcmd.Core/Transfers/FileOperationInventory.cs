// @implements queue-operations, file-system-access
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public static class FileOperationInventory
{
    public static async Task CountAsync(FileOperationJob job, IFileOperationStore store, Action changed)
    {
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
                await CountEntryAsync(current, job, store, changed);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                job.TotalsComplete = false;
            }
        }
    }

    private static async Task<OperationWork> CountEntryAsync(FileEntry entry, FileOperationJob job, IFileOperationStore store, Action changed)
    {
        job.Token.ThrowIfCancellationRequested();
        job.CurrentPath = entry.FullPath;
        if (!entry.IsDirectory)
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
        long files = 0, bytes = 0;
        if (!entry.IsLink)
        {
            try
            {
                foreach (var child in await store.ReadDirectoryAsync(entry.FullPath, job.Token))
                {
                    var work = await CountEntryAsync(child, job, store, changed);
                    files += work.Files;
                    bytes += work.Bytes;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                job.TotalsComplete = false;
            }
        }
        var total = new OperationWork(files, bytes);
        job.RecordDirectoryWork(entry.FullPath, total);
        changed();
        return total;
    }
}

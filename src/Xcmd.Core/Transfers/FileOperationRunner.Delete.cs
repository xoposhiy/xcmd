// @implements delete-entries
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public sealed partial class FileOperationRunner
{
    private sealed partial class Run
    {
        private async Task<bool> RemoveAsync(FileEntry entry)
        {
            var complete = true;
            if (job.Request.Kind != FileOperationKind.Recycle && entry.IsDirectory && !entry.IsLink)
                foreach (var child in await store.ReadDirectoryAsync(entry.FullPath, Token))
                    complete = await AttemptAsync(child, null) && complete;
            var recycle = job.Request.Kind == FileOperationKind.Recycle;
            if (complete)
                await store.RemoveAsync(entry, recycle, Token);
            var kind = complete ? FileOutcomeKind.Completed : FileOutcomeKind.Partial;
            var message = complete ? null : "Some items could not be removed. The folder was kept.";
            // The recycle bin takes a folder as one entry. A deletion records the children one by one.
            if (recycle)
                job.RecordTree(entry, null, kind, message);
            else
                job.Record(entry, null, kind, message);
            changed();
            return complete;
        }
    }
}

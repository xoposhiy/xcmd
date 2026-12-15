// @implements transfer-entries, resolve-conflicts, extract-entries
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public sealed partial class FileOperationRunner
{
    private sealed partial class Run
    {
        // Conflict decisions that apply to all later conflicts of the same kind: (source is a folder, target is a folder or link).
        private readonly Dictionary<(bool, bool), ConflictDecision> decisions = [];
        private readonly HashSet<(string Source, string Destination)> copiedFiles = [];

        private async Task<bool> TransferAsync(FileEntry source, string destination)
        {
            var target = await store.InspectAsync(destination, Token);
            if (target != null && await MatchesAsync(source, target))
                return await KeepMatchingTargetAsync(source, destination);
            var replace = target != null && !MergesFolders(source, target);
            if (replace)
            {
                var decision = await DecideAsync(source, target!);
                if (decision.Action == ConflictAction.Skip)
                    return Skip(source, destination);
                if (decision.Action == ConflictAction.Rename)
                    return await RenameAsync(source, destination, decision.NewName);
                EnsureReplaceable(source, target!);
            }
            if (job.Request.Kind == FileOperationKind.Move && (target == null || replace) && await store.TryMoveAsync(source, destination, replace, Token))
            {
                Complete(source, destination);
                return true;
            }
            if (!source.IsDirectory)
                return await CopyFileAsync(source, destination, replace);
            return await CopyFolderAsync(source, destination, target == null);
        }

        // A file with the same contents and metadata is already at the destination.
        // A move removes the source only when this run copied that file.
        private async Task<bool> KeepMatchingTargetAsync(FileEntry source, string destination)
        {
            if (job.Request.Kind == FileOperationKind.Move && copiedFiles.Contains((source.FullPath, destination)))
            {
                await store.RemoveAsync(source, false, Token);
                Complete(source, destination);
                return true;
            }
            return Skip(source, destination, "Contents and metadata match.");
        }

        private static void EnsureReplaceable(FileEntry source, FileEntry target)
        {
            if (source.IsDirectory || target.IsDirectory || target.IsLink)
                throw new IOException("Replace is available only for regular files. Skip this item or choose another name.");
        }

        private static bool MergesFolders(FileEntry source, FileEntry target) => source.IsDirectory && target.IsDirectory && !target.IsLink;

        // A skipped source stays in place, so a move is not complete.
        private bool Skip(FileEntry source, string destination, string? message = null)
        {
            job.RecordTree(source, destination, FileOutcomeKind.Skipped, message);
            changed();
            return job.Request.Kind == FileOperationKind.Copy;
        }

        private async Task<bool> RenameAsync(FileEntry source, string destination, string? newName)
        {
            var error = PanelRules.ValidateName(newName ?? "");
            if (error != null)
                throw new ArgumentException(error);
            return await AttemptAsync(source, Path.Combine(Path.GetDirectoryName(destination)!, newName!));
        }

        private async Task<bool> MatchesAsync(FileEntry source, FileEntry target) =>
            !source.IsDirectory && !target.IsDirectory && !target.IsLink && source.Size == target.Size &&
            source.ModifiedUtc == target.ModifiedUtc && await store.AreIdenticalAsync(source, target, Token);

        private async Task<bool> CopyFolderAsync(FileEntry source, string destination, bool create)
        {
            if (create)
                await store.CreateFolderAsync(destination, Token);
            var complete = true;
            foreach (var child in await store.ReadDirectoryAsync(source.FullPath, Token))
                complete = await AttemptAsync(child, Path.Combine(destination, child.Name)) && complete;
            if (create && complete)
                await store.CopyMetadataAsync(source.FullPath, destination, Token);
            if (complete && job.Request.Kind == FileOperationKind.Move)
                await store.RemoveAsync(source, false, Token);
            job.Record(source, destination, complete ? FileOutcomeKind.Completed : FileOutcomeKind.Partial,
                complete ? null : "Some items were skipped or failed. Remaining source items were kept.");
            changed();
            return complete;
        }

        private async Task<bool> CopyFileAsync(FileEntry source, string destination, bool replace)
        {
            var before = job.BytesTransferred;
            var progress = new TransferProgress(job, changed, source.FullPath, before);
            long copied;
            try
            {
                copied = await store.CopyAsync(source.FullPath, destination, replace, progress.Reporter, Token);
            }
            catch { progress.Undo(); throw; }
            finally { progress.Stop(); }
            job.BytesTransferred = before + copied;
            copiedFiles.Add((source.FullPath, destination));
            if (job.Request.Kind == FileOperationKind.Move)
                await store.RemoveAsync(source, false, Token);
            Complete(source, destination);
            return true;
        }

        private async Task<ConflictDecision> DecideAsync(FileEntry source, FileEntry target)
        {
            var key = (source.IsDirectory, target.IsDirectory || target.IsLink);
            if (decisions.TryGetValue(key, out var saved))
                return saved;
            SetState(FileOperationState.WaitingForConflict);
            var decision = await resolveConflict(new(source, target), Token);
            if (decision.Action == ConflictAction.Cancel)
                job.Cancel();
            Token.ThrowIfCancellationRequested();
            SetState(FileOperationState.Running);
            if (decision.ApplyToAll && decision.Action is ConflictAction.Skip or ConflictAction.Replace)
                decisions[key] = decision;
            return decision;
        }


        // Shows the bytes that one store call reports for the current path. Reports that arrive after the call ends are ignored.
        private sealed class TransferProgress
        {
            private readonly FileOperationJob job;
            private readonly long before;
            private bool active = true;

            public TransferProgress(FileOperationJob job, Action changed, string path, long before)
            {
                this.job = job;
                this.before = before;
                Reporter = new Progress<long>(bytes =>
                {
                    if (!active || job.State != FileOperationState.Running || job.CurrentPath != path)
                        return;
                    job.BytesTransferred = before + bytes;
                    job.CurrentFileBytes = bytes;
                    changed();
                });
            }

            public IProgress<long> Reporter
            {
                get;
            }

            public void Stop() => active = false;

            // A failed call leaves no bytes of the current file in the totals.
            public void Undo()
            {
                Stop();
                job.BytesTransferred = before;
                job.CurrentFileBytes = 0;
            }
        }
    }
}

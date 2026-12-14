// @implements browse-snapshot, inspect-commit-changes, inspect-working-changes, read-diff, read-working-file-diff
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;
using Xcmd.Core.Repository;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Features.Git;

public sealed partial class GitHistoryController
{
    public void ViewCurrent()
    {
        var panel = activePanel();
        if (!panel.HasHistory || panel.Current is not { } row)
            return;
        var directory = panel.Session.DirectoryPath;
        actions.Start("Opening Git view", token => ViewAsync(panel, directory, row.Entry, token, openInDiff: true), opensViewer: true);
    }

    private async Task ViewAsync(PanelView panel, string directory, FileEntry entry, CancellationToken token, bool openInDiff = false)
    {
        var current = GitPath.Parse(directory);
        if (entry.IsParent && current.Kind == "tree")
        {
            await OpenChangesAsync(panel, directory, token);
            return;
        }
        var path = entry.IsParent ? directory : entry.FullPath;
        var target = GitPath.Parse(path);
        var document = target switch
        {
            { Kind: "working" } when entry.IsParent || entry.IsDirectory => await WorkingTreeDocumentAsync(panel, directory, token),
            { Kind: "working" } => await WorkingFileDocumentAsync(target, token),
            { Revision.Length: > 0 } when entry.IsParent || current.Kind == "log" =>
                await CommitDocumentAsync(path, target, entry.IsParent ? current.RelativePath : "", token),
            { Revision.Length: > 0 } when !entry.IsDirectory && entry.IsLink =>
                InvalidSelection("Submodule contents belong to a separate repository."),
            { Revision.Length: > 0 } when !entry.IsDirectory => await SnapshotDocumentAsync(directory, target, openInDiff, token),
            _ => InvalidSelection("Select a commit, a file, or the parent row inside a commit.")
        };
        if (document == null)
            return;
        token.ThrowIfCancellationRequested();
        viewFile(document);
    }

    private ViewerDocument? InvalidSelection(string message)
    {
        ui.SetError(message);
        return null;
    }

    private async Task<ViewerDocument> WorkingFileDocumentAsync(GitLocation target, CancellationToken token)
    {
        var file = await documents.WorkingFileAsync(target.Repository, target.RelativePath, token);
        return Report(file, target.RelativePath + " · Working tree view · read-only");
    }

    private async Task<ViewerDocument?> WorkingTreeDocumentAsync(PanelView panel, string directory, CancellationToken token)
    {
        if (!await panel.LoadAsync(directory, preserveSelection: true, cancellationToken: token))
            return null;
        var scope = files.Scope(directory).Label;
        var report = await documents.WorkingTreeAsync(scope, files.CapturedWorkingChanges(directory), token);
        return Report(report, "Working tree · " + scope + " · read-only");
    }

    private async Task<ViewerDocument> CommitDocumentAsync(string path, GitLocation target, string scope, CancellationToken token)
    {
        var changes = await files.ChangesAsync(path, token);
        var scoped = changes.Where(change => GitHistoryRules.InScope(scope, change.Path, change.PreviousPath)).ToArray();
        var report = await documents.CommitAsync(target.Repository, files.Commit(path), scoped, token, scope);
        return Report(report, "Commit details · " + ShortId(target.Revision) + " · Scope: /" + scope + " · read-only");
    }

    private async Task<ViewerDocument> SnapshotDocumentAsync(string directory, GitLocation target, bool openInDiff, CancellationToken token)
    {
        var change = (await files.ChangesAsync(directory, token)).FirstOrDefault(change => change.Path == target.RelativePath);
        var document = await documents.CommitFileAsync(target, change, token);
        return document with
        {
            OpenInDiff = openInDiff && change != null
        };
    }

    private ViewerDocument Report(string path, string caption)
    {
        var temporary = documents.Owns(path);
        return new(path, caption, IsTemporary: temporary)
        {
            IsWorkingFile = !temporary
        };
    }

    public void DiffCurrent()
    {
        var panel = activePanel();
        if (panel.Current is not { Entry.IsDirectory: false } row)
        {
            ui.SetError("Select a changed repository file to compare.");
            return;
        }
        var directory = panel.Session.DirectoryPath;
        var entry = row.Entry;
        actions.Start("Preparing Git diff", token => DiffAsync(directory, entry, token), opensViewer: true);
    }

    private async Task DiffAsync(string directory, FileEntry entry, CancellationToken token)
    {
        string root, path;
        string? revision = null;
        GitCommitChange? change = null;
        if (GitPath.IsEntry(directory))
        {
            var location = GitPath.Parse(entry.FullPath);
            root = location.Repository;
            path = location.RelativePath;
            if (location.Revision.Length > 0)
            {
                revision = location.Revision;
                change = (await files.ChangesAsync(directory, token)).FirstOrDefault(item => item.Path == path);
                if (change == null)
                {
                    ui.SetError("This file did not change in the selected commit.");
                    return;
                }
            }
        }
        else
        {
            if (ArchivePath.IsEntry(entry.FullPath))
            {
                ui.SetError("Select a changed repository file to compare.");
                return;
            }
            var scope = await reader.ResolveAsync(entry.FullPath, token);
            root = scope.Root;
            path = scope.Path;
        }
        var report = await documents.DiffAsync(root, path, revision, change, token);
        token.ThrowIfCancellationRequested();
        viewFile(new(report, "Diff · " + path + " · " + (revision == null ? "HEAD → working tree" : "first parent → " + ShortId(revision)) + " · read-only", IsTemporary: true));
    }

    private static string ShortId(string revision) => revision[..Math.Min(10, revision.Length)];
}

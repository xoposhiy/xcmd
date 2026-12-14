// @implements browse-history, browse-snapshot, inspect-commit-changes, inspect-working-changes, read-diff, open-other-panel
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;
using Xcmd.Core.Repository;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Features.Git;

public sealed partial class GitHistoryController
{
    private readonly Func<PanelView> activePanel;
    private readonly Func<PanelView> oppositePanel;
    private readonly Action<PanelView> activate;
    private readonly UiActions ui;
    private readonly GitHistoryReader reader = new();
    private readonly GitHistoryDocuments documents = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Action<ViewerDocument> viewFile;
    private readonly GitActionRunner actions;
    private GitFileSystem files = null!;
    private readonly List<(MenuItem Item, bool HistoryAllowed, bool SessionsAllowed)> menuItems = [];
    private readonly HashSet<MenuItem> sortItems = [];
    private readonly Dictionary<MenuItem, (string Kind, string Hint)> commitViewItems = [];

    internal GitHistoryController(Window window, Func<PanelView> activePanel, Func<PanelView> oppositePanel,
        Action<PanelView> activate, UiActions ui, Func<bool> hasError, Action cancelPanelLoads, Action<ViewerDocument> viewFile)
    {
        this.activePanel = activePanel;
        this.oppositePanel = oppositePanel;
        this.activate = activate;
        this.ui = ui;
        this.viewFile = viewFile;
        actions = new GitActionRunner(ui, hasError, lifetime.Token);
        window.Closing += (_, _) => { lifetime.Cancel(); cancelPanelLoads(); };
        window.Closed += (_, _) => { _ = Task.Run(documents.Dispose); };
    }

    internal IFileSystem Wrap(IFileSystem fileSystem) => files = new GitFileSystem(fileSystem, reader);

    public void RegisterMenuItem(MenuItem item, bool historyAllowed, bool sessionsAllowed = false)
    {
        menuItems.Add((item, historyAllowed, sessionsAllowed));
        UpdateCommands();
    }
    public void MarkSort(MenuItem item)
    {
        sortItems.Add(item);
        UpdateCommands();
    }
    public void RequireGitView(MenuItem item, string kind, string hint)
    {
        commitViewItems[item] = (kind, hint);
        UpdateCommands();
    }

    public void UpdateCommands()
    {
        var panel = activePanel();
        var kind = panel.HasHistory ? GitPath.Parse(panel.Session.DirectoryPath).Kind : null;
        foreach (var (item, allowed, sessionsAllowed) in menuItems)
        {
            var enabled = !panel.HasHistory || allowed;
            if (sortItems.Contains(item) && kind == "log")
                enabled = false;
            if (commitViewItems.TryGetValue(item, out var view))
                enabled = kind == view.Kind;
            if (panel.ShowsSpecialSource)
                enabled = sessionsAllowed;
            item.IsEnabled = enabled;
            ToolTip.SetTip(item, enabled ? null : panel.ShowsSpecialSource ? "Choose a file panel to use this command." : sortItems.Contains(item) ? "Git history is ordered newest first. File sorting is unchanged."
                : view.Hint ?? "Unavailable in Git history. Choose a regular folder.");
        }
    }

    public void Open(bool selectedItem)
    {
        var source = activePanel();
        if (source.HasHistory)
        {
            ui.SetError("Close this log before opening another history.");
            return;
        }
        var path = selectedItem && source.Current is { Entry.IsParent: false } row ? row.Entry.FullPath : source.Session.DirectoryPath;
        if (ArchivePath.IsEntry(path))
        {
            ui.SetError("Git history is available for repository files and folders.");
            return;
        }
        var destination = oppositePanel();
        actions.Start("Opening Git log", async token =>
        {
            var log = await files.OpenLogAsync(path, token);
            token.ThrowIfCancellationRequested();
            if (!await destination.OpenHistoryAsync(log, token))
            {
                if (!token.IsCancellationRequested)
                    ui.SetError(destination.Session.Error);
                return;
            }
            token.ThrowIfCancellationRequested();
            destination.LeaveSpecialSource();
            activate(destination);
            destination.FocusCurrent();
        });
    }

    public Task OpenCurrentAsync(PanelView panel)
    {
        var entry = panel.Current?.Entry;
        return entry == null ? Task.CompletedTask : actions.RunAsync("Opening Git location", token => NavigateAsync(panel, entry, token), opensViewer: !entry.IsDirectory);
    }

    internal bool TryLocateWorkingEntry(PanelView source, PanelView destination)
    {
        if (source.Current is not { Entry: { IsParent: false } entry } || !GitPath.IsEntry(entry.FullPath))
            return false;
        var location = GitPath.Parse(entry.FullPath);
        if (location.RelativePath.Length == 0)
            return false;
        ui.Execute(() => LocateWorkingEntryAsync(destination, location, entry.IsDirectory));
        return true;
    }

    private async Task LocateWorkingEntryAsync(PanelView destination, GitLocation location, bool isDirectory)
    {
        var path = Path.Join(location.Repository, location.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        var directory = isDirectory ? path : Path.GetDirectoryName(path)!;
        var fileName = isDirectory ? null : Path.GetFileName(path);
        if (!await destination.LoadAsync(directory, selectName: fileName))
        {
            ui.SetError(destination.Session.Error);
            return;
        }
        destination.LeaveSpecialSource();
        if (fileName != null)
        {
            if (!string.Equals(destination.Current?.Entry.FullPath, path, StringComparison.OrdinalIgnoreCase))
            {
                ui.SetStatus("The file is missing from the working directory.");
                return;
            }
            destination.Table.UpdateLayout();
            destination.Table.ScrollIntoView(destination.Table.SelectedIndex);
        }
        ui.SetStatus("Ready");
    }

    private async Task NavigateAsync(PanelView panel, FileEntry entry, CancellationToken token)
    {
        if (entry.IsParent)
        {
            await panel.BackHistoryAsync(token);
            return;
        }
        var location = GitPath.Parse(entry.FullPath);
        if (location.Kind == "more")
        {
            await files.LoadMoreAsync(entry.FullPath, token);
            await panel.LoadAsync(panel.Session.DirectoryPath, preserveSelection: true, cancellationToken: token);
        }
        else if (entry.IsDirectory)
        {
            var opened = location.Kind == "commit"
                ? await panel.OpenHistoryAsync(entry.FullPath, token)
                : await panel.LoadAsync(entry.FullPath, selectName: "..", cancellationToken: token);
            if (!opened && !token.IsCancellationRequested)
                ui.SetError(panel.Session.Error);
        }
        else
        {
            await ViewAsync(panel, panel.Session.DirectoryPath, entry, token);
            return;
        }
        if (!token.IsCancellationRequested)
            panel.FocusCurrent();
    }

    public void ShowChanges()
    {
        var panel = activePanel();
        var path = panel.Session.DirectoryPath;
        if (!GitPath.HasRevision(path))
        {
            ui.SetError("Open a commit snapshot first.");
            return;
        }
        actions.Start("Opening changed files", token => OpenChangesAsync(panel, path, token));
    }

    public void ShowSnapshot()
    {
        var panel = activePanel();
        var location = GitPath.Parse(panel.Session.DirectoryPath);
        var target = GitPath.Tree(location.Repository, location.Context, location.Revision);
        actions.Start("Opening commit snapshot", token => OpenFolderAsync(panel, target, token));
    }

    private Task OpenChangesAsync(PanelView panel, string path, CancellationToken token)
    {
        var location = GitPath.Parse(path);
        var target = GitPath.Changes(location.Repository, location.Context, location.Revision, location.RelativePath);
        return OpenFolderAsync(panel, target, token);
    }

    private async Task OpenFolderAsync(PanelView panel, string target, CancellationToken token)
    {
        if (!await panel.LoadAsync(target, selectName: "..", cancellationToken: token))
            ui.SetError(panel.Session.Error);
        if (!token.IsCancellationRequested)
            panel.FocusCurrent();
    }

    public bool CancelPending(KeyEventArgs e) => e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && actions.Cancel();

    internal bool BlocksViewerNavigation(Key key) => actions.IsOpeningViewer &&
        key is Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End or Key.Enter or Key.Back;
}

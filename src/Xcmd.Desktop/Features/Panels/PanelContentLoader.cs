// @implements navigate-panels, refresh-entries, browse-history
using Xcmd.Core.Browsing;
using Xcmd.Core.Repository;
using Xcmd.Desktop.Features.Panels.Files;
using Xcmd.Desktop.Features.Panels.Git;
using Xcmd.Desktop.Features.Panels.Table;

namespace Xcmd.Desktop.Features.Panels;

internal sealed class PanelContentLoader(PanelSession session, PanelFileTable table, PanelRename rename, GitStatusView git,
    PanelReturnLocations returnLocations, Func<PanelReturnPoint> captureReturnPoint, Func<bool> isSearchOpen)
{
    private int? navigation;
    private int revision;

    public event Action? LoadingRequested;
    public event Action<string, string[], string?>? DirectoryLoaded;
    public event Action? StateChanged;

    public void InvalidateNavigation()
    {
        revision++;
        navigation = null;
    }

    public void PrepareSearch()
    {
        LoadingRequested?.Invoke();
        session.CancelLoad();
        rename.Cancel();
    }

    // Navigation owns publication until the directory header is ready.
    public int? BeginRefresh() => navigation == null ? ++revision : null;
    public bool CanRefresh(int request) => request == revision && navigation == null;

    public async Task<bool> LoadAsync(string directory, PanelLoadOptions options, CancellationToken cancellationToken = default)
    {
        var request = ++revision;
        navigation = request;
        try
        {
            return await LoadDirectoryAsync(request, directory, options, cancellationToken);
        }
        finally
        {
            if (navigation == request)
                navigation = null;
        }
    }

    private async Task<bool> LoadDirectoryAsync(int request, string directory, PanelLoadOptions options, CancellationToken cancellationToken)
    {
        var historyReturn = options.HistoryReturn ?? (GitPath.IsEntry(directory) && !GitPath.IsEntry(session.DirectoryPath) ? captureReturnPoint() : null);
        PrepareDirectoryLoad(options.PreserveSelection);
        if (request != revision)
            return false;
        var selected = options.PreserveSelection ? table.Selection.SelectedNames() : [];
        var previousPath = session.DirectoryPath;
        if (!await session.LoadAsync(directory, cancellationToken, options.NearestExistingParent))
        {
            if (request == revision)
                StateChanged?.Invoke();
            return false;
        }
        if (!CanPublish(request, cancellationToken))
            return false;
        git.SetDirectory(session.DirectoryPath);
        await git.DirectoryReady;
        if (!CanPublish(request, cancellationToken))
            return false;
        var selectName = options.SelectName ?? (options.PreserveSelection ? table.Selection.Current?.Name : session.RememberedCursor);
        returnLocations.ApplyDirectory(session.DirectoryPath, historyReturn);
        DirectoryLoaded?.Invoke(previousPath, selected, selectName);
        return true;
    }

    private void PrepareDirectoryLoad(bool preserveSelection)
    {
        LoadingRequested?.Invoke();
        rename.Cancel();
        if (!preserveSelection)
            table.Selection.SetKeyboardMarks(false);
        if (!isSearchOpen())
            session.RememberCursor(table.Selection.Current?.Name);
    }

    public void ShowRows(string[] selected, string? current) =>
        table.ReplaceRows(session, CreateRows(), showMeasurements: true, new(selected, current));

    private List<FileRow> CreateRows() => session.Entries.Select(entry => new FileRow(entry)).ToList();

    private bool CanPublish(int request, CancellationToken token) => request == revision && !token.IsCancellationRequested;

    public async Task<bool> LoadAccessibleAsync(string directory)
    {
        while (true)
        {
            var request = revision + 1;
            if (await LoadAsync(directory, new()))
                return true;
            var parent = ArchivePath.Parent(directory);
            if (request != revision || parent == null || session.Error == null)
                return false;
            directory = parent;
        }
    }

    public async Task<bool> RefreshDirectoryAsync(Func<bool> canApply, Func<bool> canFocus)
    {
        if (BeginRefresh() is not { } request)
            return false;
        var directory = session.DirectoryPath;
        var hadFocus = table.Table.IsKeyboardFocusWithin;
        if (!await session.LoadAsync(directory))
        {
            var recovered = await RecoverDirectoryAsync(request, directory, canApply);
            if (recovered && hadFocus && canApply() && canFocus())
                table.Selection.FocusCurrent();
            return recovered;
        }
        if (!CanRefresh(request) || !canApply() || rename.EditingRow != null || session.DirectoryPath != directory)
            return false;
        if (table.Rows.Select(row => row.Entry).SequenceEqual(session.Entries))
            StateChanged?.Invoke();
        else
            table.RefreshRows(session, CreateRows(), showMeasurements: true);
        return true;
    }

    private async Task<bool> RecoverDirectoryAsync(int request, string directory, Func<bool> canApply)
    {
        if (!CanRefresh(request) || session.Error == null || session.DirectoryPath != directory || !canApply())
            return false;
        return await LoadAccessibleAsync(directory);
    }
}

/// <summary>How a panel loads a directory.</summary>
/// <param name="PreserveSelection">Keep the marked names and the current row.</param>
/// <param name="SelectName">The row to select after the load; it overrides the kept or remembered cursor.</param>
/// <param name="NearestExistingParent">Open the nearest existing parent when the directory is missing.</param>
/// <param name="HistoryReturn">The location to return to when the panel leaves Git history.</param>
internal readonly record struct PanelLoadOptions(bool PreserveSelection = false, string? SelectName = null,
    bool NearestExistingParent = false, PanelReturnPoint? HistoryReturn = null);

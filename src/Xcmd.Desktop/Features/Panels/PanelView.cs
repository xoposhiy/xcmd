// @implements readable-panels, navigate-panels, recent-locations, sort-entries, rename-entry, quick-view-file, view-recent-agent-sessions, resume-agent-session, browse-agentic-skills, report-control, recognize-file-types
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Browsing;
using Xcmd.Core.Repository;
using Xcmd.Core.Sessions;
using Xcmd.Core.Transfers;
using Xcmd.Desktop.Features.Panels.Files;
using Xcmd.Desktop.Features.Panels.Git;
using Xcmd.Desktop.Features.Panels.Sources;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Infrastructure.Git;
using Xcmd.Infrastructure.LocalFiles;

namespace Xcmd.Desktop.Features.Panels;

public sealed partial class PanelView : Border
{
    private readonly PanelFileTable fileTable;
    private readonly PanelLocationHeader header;
    private readonly PanelContentLoader loader;
    private readonly PanelSearchView search;
    private readonly PanelStateRestore stateRestore;
    private readonly PanelHistoryNavigation history;
    private readonly PanelShellInput shellInput;
    private readonly PanelRows panelRows;
    private readonly PanelFooter footer;
    private readonly PanelRename rename;
    private readonly GitPanelRows gitRows = new();
    private readonly GitCommitMessageView commitMessage;
    private readonly Grid files;
    private readonly Grid views = new Grid().WithFeedbackId("PanelView.views");
    private AgentSessionView? sessions;
    private bool panelActive;
    public bool ShowsAgentSessions => sessions?.IsVisible == true;
    public bool ShowsSpecialSource => ShowsAgentSessions || ShowsAgentSkills;
    internal SessionAgent? AgentFilter
    {
        get; private set;
    }
    internal Control SourceMenuAnchor => ShowsAgentSkills ? skills!.Heading : ShowsAgentSessions ? sessions!.Heading : header.Border;
    internal AgentSession? SelectedSession => sessions?.Table.SelectedItem as AgentSession;

    public PanelSession Session
    {
        get;
    }
    public string DisplayPath => PanelLocationHeader.DisplayPath(Session);
    public TableView Table => fileTable.Table;
    public List<FileRow> Rows => fileTable.Rows;
    public FileRow? EditingRow => rename.EditingRow;
    public bool IsCommitting => rename.IsCommitting;
    public FileRow? Current => ShowsSpecialSource ? null : Selection.Current;
    public string Id
    {
        get;
    }
    public FileIconCache Icons
    {
        get;
    }
    public GitStatusView Git
    {
        get;
    }
    public static string HomeDirectory => UserDirectories.Home;

    public event Action<PanelView>? Activated;
    public event Action<PanelView>? OpenRequested;
    public event Action<PanelView>? HistoryRequested;
    public event Action<string, string>? LocationVisited;
    public event Action<PanelView>? LoadingRequested;
    public event Action<PanelView, FileRow, PixelPoint, bool>? ShellMenuRequested;
    internal event Action? CurrentEntryChanged;
    internal event Action<PanelView>? WorkedInDirectory;

    private PanelSelection Selection => fileTable.Selection;

    public PanelView(string id, IFileSystem fileSystem, FileTypes? fileTypes = null)
        : this(id, fileSystem, fileTypes, null) { }

    public PanelView(string id, IFileSystem fileSystem, FileTypes? fileTypes, IGitStatusReader? gitReader)
    {
        Id = id;
        FeedbackTarget.SetScope(this, id);
        FeedbackTarget.SetContext(this, ReadFeedbackContext);
        Name = id;
        Session = new PanelSession(fileSystem);
        Icons = new FileIconCache(this);
        Git = new GitStatusView(id, gitReader).WithFeedbackId("PanelView.Git");
        panelRows = new PanelRows(fileTypes ?? FileTypeSettings.Bundled());
        fileTable = new PanelFileTable(id, Icons, panelRows, gitRows.Column);
        header = new PanelLocationHeader(id, Git);
        rename = new PanelRename(Table, fileSystem, () => Current, ApplyRenameAsync);

        var returnLocations = new PanelReturnLocations();
        loader = new PanelContentLoader(Session, fileTable, rename, Git, returnLocations, CaptureReturnPoint, () => IsSearchResults);
        search = new PanelSearchView(Session, loader, returnLocations, fileTable, header, CaptureReturnPoint);
        stateRestore = new PanelStateRestore(Session, fileTable, panelRows, loader, search, returnLocations);
        history = new PanelHistoryNavigation(Session, loader, fileTable, returnLocations, stateRestore);
        commitMessage = new GitCommitMessageView(id, Activate).WithFeedbackId("PanelView.commitMessageArea");
        shellInput = new PanelShellInput(Table, Selection, () => EditingRow != null, Activate);

        ConfigureFrame();
        var summary = new TextBlock { FontSize = UiPalette.MetaSize, Foreground = UiPalette.Secondary }.WithFeedbackId("PanelView.summary");
        footer = new PanelFooter(summary, fileTable.LogPresentation);
        files = BuildFileContent(id, summary);
        views.Children.Add(files);
        Child = views;
        ConnectParts();
        fileTable.UpdateSort(Session.SortOrder);
    }

    private void ConfigureFrame()
    {
        Background = UiPalette.Surface;
        BorderBrush = UiPalette.Divider;
        BorderThickness = new Thickness(0, 2, 0, 0);
        CornerRadius = new CornerRadius(0);
        ClipToBounds = true;
        DetachedFromVisualTree += (_, _) => Icons.Dispose();
    }

    private Grid BuildFileContent(string id, TextBlock summary)
    {
        var content = new Grid { RowDefinitions = new RowDefinitions("34,*,0,Auto") }.WithFeedbackId("PanelView.content");
        content.Children.Add(header.Border);
        Grid.SetRow(Table, 1);
        content.Children.Add(Table);
        commitMessage.Attach(content);
        var summaryContainer = BuildFooter(id, summary);
        Grid.SetRow(summaryContainer, 3);
        content.Children.Add(summaryContainer);
        return content;
    }

    private static Border BuildFooter(string id, TextBlock summary)
    {
        summary.VerticalAlignment = VerticalAlignment.Center;
        summary.TextTrimming = TextTrimming.CharacterEllipsis;
        summary.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetAutomationId(summary, id + ".summary");
        return new Border
        {
            Name = id + "Footer",
            MinHeight = 29,
            Padding = new Thickness(8, 0),
            Child = summary,
            Background = Brushes.Transparent,
            BorderBrush = UiPalette.Divider,
            BorderThickness = new Thickness(0, 1, 0, 0),
            ClipToBounds = true
        }.WithFeedbackId("PanelView.summaryContainer");
    }

    private void ConnectParts()
    {
        fileTable.Activated += Activate;
        fileTable.RowFocused += rename.CancelOnFocusChange;
        fileTable.OpenRequested += () => { if (EditingRow == null) OpenRequested?.Invoke(this); };
        fileTable.SortRequested += SortBy;
        fileTable.RowsPublished += () =>
        {
            Background = IsSearchResults ? UiPalette.SearchResults : HasHistory ? UiPalette.GitHistory : UiPalette.Surface;
            ApplyGitStatus();
        };
        fileTable.StateChanged += UpdateSummary;
        fileTable.WorkedInDirectory += () => WorkedInDirectory?.Invoke(this);
        Git.StatusChanged += ApplyGitStatus;
        header.HistoryRequested += () => { Activate(); HistoryRequested?.Invoke(this); };
        shellInput.MenuRequested += (row, point, extended) => ShellMenuRequested?.Invoke(this, row, point, extended);
        loader.LoadingRequested += () => LoadingRequested?.Invoke(this);
        loader.DirectoryLoaded += ApplyDirectoryLoad;
        loader.StateChanged += UpdateSummary;
        stateRestore.StateChanged += UpdateSummary;
    }

    private void Activate() => Activated?.Invoke(this);

    private object? ReadFeedbackContext()
    {
        if (ShowsAgentSkills)
            return new
            {
                panelMode = "agentSkills"
            };
        return !ShowsSpecialSource && HasHistory
            ? new
            {
                panelMode = "git",
                gitView = GitPath.Parse(Session.DirectoryPath).Kind
            }
            : null;
    }

    public PanelState CaptureState() => stateRestore.CaptureState();
    private PanelReturnPoint CaptureReturnPoint() => stateRestore.CaptureReturnPoint();
    public Task<bool> RestoreStateAsync(PanelState state) => stateRestore.RestoreStateAsync(state);
    public void RestoreScroll(PanelState state) => stateRestore.RestoreScroll(state);

    public Task<bool> LoadAsync(string directory, bool preserveSelection = false, string? selectName = null,
        CancellationToken cancellationToken = default) =>
        loader.LoadAsync(directory, new(preserveSelection, selectName), cancellationToken);

    /// <summary>Loads the directory or, when it is missing, its nearest existing parent.</summary>
    public Task<bool> LoadNearestExistingAsync(string directory) =>
        loader.LoadAsync(directory, new(NearestExistingParent: true));

    public Task<bool> LoadAccessibleAsync(string directory) => loader.LoadAccessibleAsync(directory);

    public Task<bool> RefreshAsync(Func<bool> canApply, Func<bool> canFocus) => IsSearchResults
        ? search.RefreshAsync(canApply) : loader.RefreshDirectoryAsync(canApply, canFocus);

    private void ApplyDirectoryLoad(string previousPath, string[] selected, string? selectName)
    {
        search.Close();
        panelRows.ClearMeasurements();
        loader.ShowRows(selected, selectName);
        header.ShowDirectory(Session);
        fileTable.SetAccessibleName("Files in " + Session.DirectoryPath);
        if (!previousPath.Equals(Session.DirectoryPath, StringComparison.OrdinalIgnoreCase))
            LocationVisited?.Invoke(previousPath, Session.DirectoryPath);
        UpdateSummary();
    }

    public bool HasHistory => history.IsOpen;
    public Task<bool> OpenHistoryAsync(string location, CancellationToken cancellationToken = default) => history.OpenAsync(location, cancellationToken);
    public Task ExitHistoryAsync() => history.ExitAsync();
    public Task BackHistoryAsync(CancellationToken cancellationToken = default) => history.BackAsync(cancellationToken);

    public bool IsSearchResults => search.IsOpen;
    public string OperationDirectory => search.OperationDirectory;
    public void ShowSearchResults(string root, IReadOnlyList<FileSearchResult> results, string? selectedPath = null) =>
        search.Show(root, results, selectedPath);
    public Task ExitSearchResultsAsync() => search.ExitAsync(stateRestore.RestoreReturnPointAsync);

    public void SortBy(SortField field)
    {
        CancelRename();
        var selected = SelectedNames();
        var current = Current?.Name;
        Session.SortBy(field);
        if (IsSearchResults)
            search.ShowRows(selected, current);
        else
            loader.ShowRows(selected, current);
        fileTable.UpdateSort(Session.SortOrder);
    }

    public void ResetColumns() => fileTable.Columns.Reset();

    public string[] SelectedNames() => Selection.SelectedNames();
    public void FocusCurrent(bool scrollIntoView = true)
    {
        if (SpecialTable is { } table)
            table.FocusRow(table.SelectedIndex, scrollIntoView);
        else
            Selection.FocusCurrent(scrollIntoView);
    }

    internal Task ShowAgentSessionsAsync(IAgentSessions source, SessionAgent? filter)
    {
        AgentFilter = filter;
        PrepareSpecialSource();
        if (sessions == null)
        {
            sessions = new AgentSessionView().WithFeedbackId("PanelView.agentSessions");
            sessions.Table.RowOpened += () => OpenRequested?.Invoke(this);
            sessions.GotFocus += (_, _) => Activate();
            sessions.PointerPressed += (_, _) => Activate();
            views.Children.Add(sessions);
        }
        files.IsVisible = false;
        sessions.IsVisible = true;
        FocusCurrent();
        return sessions.LoadAsync(source, filter, panelActive && (TopLevel.GetTopLevel(this) as Window)?.IsActive == true);
    }

    internal void WindowActivationChanged(bool active) => UpdateFocus(active, windowReturned: active);

    internal void LeaveSpecialSource()
    {
        if (ShowsAgentSessions)
        {
            sessions!.Cancel();
            sessions.IsVisible = false;
        }
        if (ShowsAgentSkills)
        {
            skills!.Cancel();
            skills.IsVisible = false;
            SkillsClosed?.Invoke();
        }
        files.IsVisible = true;
    }

    private void PrepareSpecialSource()
    {
        LeaveSpecialSource();
        CancelRename();
        loader.InvalidateNavigation();
        Session.CancelLoad();
    }

    private PanelTable? SpecialTable => ShowsAgentSkills ? skills!.Table : ShowsAgentSessions ? sessions!.Table : null;
    internal bool HandleCursorKey(KeyEventArgs e) => (SpecialTable ?? fileTable.Table).HandleCursorKey(e);
    public void SelectRow(FileRow row) => Selection.SelectRow(row);
    internal bool TryRevealFile(string path)
    {
        var file = Rows.Find(row => !row.Entry.IsDirectory && row.Entry.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (file == null)
            return false;
        Selection.ApplyRows([], file.Name);
        UpdateSummary();
        Table.ScrollIntoView(file);
        return true;
    }

    public void ClearMarks() => Selection.ClearMarks();

    public TextBox? RenameEditor => rename.Editor;
    public void BeginRename() => rename.Begin();
    public void CancelRename() => rename.Cancel();
    public Task<FileOperationError?> CommitRenameAsync() => rename.CommitAsync();

    private async Task ApplyRenameAsync(FileEntry entry, string name)
    {
        search.Rename(entry, name);
        if (IsSearchResults)
            await search.RefreshAsync(() => true);
        else
            await LoadAsync(Session.DirectoryPath, selectName: name);
    }

    internal void CancelShellPress() => shellInput.CancelPress();
    internal void FocusDragRow(FileRow row) => Selection.FocusPointerRow(row);
    internal void SelectClickedRow(FileRow row, bool toggle) => Selection.SelectClickedRow(row, toggle);

    public TextBox CommitMessage => commitMessage.Editor;
    public bool IsCommitMessageLoading => commitMessage.IsLoading;
    public bool IsCommitMessageVisible => commitMessage.IsVisible;
    public bool HasCommitMessageFocus => commitMessage.IsKeyboardFocusWithin;
    public void HandleCommitMessageKey(KeyEventArgs e) => commitMessage.HandleKey(e, () => FocusCurrent());

    public void SetActive(bool active)
    {
        panelActive = active;
        UpdateFocus((TopLevel.GetTopLevel(this) as Window)?.IsActive == true);
    }

    private void UpdateFocus(bool windowActive, bool windowReturned = false)
    {
        var active = panelActive && windowActive;
        Selection.SetActive(active);
        sessions?.Table.Classes.Set("active-panel", active);
        skills?.Table.Classes.Set("active-panel", active);
        if (ShowsAgentSessions)
            sessions!.SetRefreshFocus(active, windowReturned);
        BorderBrush = active ? UiPalette.Focus : Brushes.Transparent;
    }

    public void SetCutPaths(IEnumerable<string> paths) => panelRows.SetCutPaths(paths);
    public void SetFileTypes(FileTypes types) => panelRows.SetFileTypes(types);
    internal FileTypes FileTypes => panelRows.FileTypes;
    public void ShowNameMatches(NameJump? search)
    {
        if (search == null || ShowsAgentSkills)
            skills?.ShowNameMatches(search);
        if (search == null || !ShowsAgentSkills)
            panelRows.ShowNameMatches(search);
    }

    public void SetDirectorySize(DirectoryMeasurement measurement)
    {
        if (panelRows.SetMeasurement(measurement))
            UpdateSummary();
    }

    private void ApplyGitStatus() => fileTable.Columns.ShowGit(gitRows.Update(Rows, Git, Session.DirectoryPath, IsSearchResults));

    private void UpdateSummary()
    {
        var previous = Selection.UpdateHighlights();
        footer.Update(Session, Rows, Selection.MarkedRows, IsSearchResults);
        commitMessage.Update(Session, Current?.Entry);
        if (Selection.CurrentEntryChanged(previous))
            CurrentEntryChanged?.Invoke();
    }
}

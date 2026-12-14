// @implements navigate-panels, jump-to-name, recent-locations, favorite-locations, recognize-file-types, create-folder, create-file, queue-operations, find-files, quick-view-file, browse-archives, open-external-tool, run-command, try-local-release, view-recent-agent-sessions, resume-agent-session, inspect-ci-status
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Xcmd.Core.Browsing;
using Xcmd.Core.Commands;
using Xcmd.Core.Lifecycle;
using Xcmd.Core.Sessions;
using Xcmd.Core.Skills;
using Xcmd.Core.Transfers;
using Xcmd.Desktop.Features.CommandLine;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.FileOperations;
using Xcmd.Desktop.Features.FileOperations.Dialogs;
using Xcmd.Desktop.Features.FileOperations.Shell;
using Xcmd.Desktop.Features.Git;
using Xcmd.Desktop.Features.Navigation;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Search;
using Xcmd.Desktop.Features.Viewer.Hosting;
using Xcmd.Desktop.Workspace.Shortcuts;
using Xcmd.Infrastructure.Archives;
using Xcmd.Infrastructure.ExternalTools;
using Xcmd.Infrastructure.LocalFiles;

namespace Xcmd.Desktop.Workspace;

using Xcmd.Desktop.Workspace.Frame;

public sealed record ExternalToolPaths(string? Editor, string? Claude, string? Comparison);

public sealed partial class CommanderWindow : Window
{
    private readonly TextBlock status = new TextBlock() { Text = "Ready", FontSize = UiPalette.MetaSize, Foreground = UiPalette.Secondary }.WithFeedbackId("CommanderWindow.status");
    private int pendingActions;
    private readonly TextBlock updateMessage = new TextBlock() { FontSize = UiPalette.MetaSize }.WithFeedbackId("CommanderWindow.updateMessage");
    private long lastInput = Stopwatch.GetTimestamp();
    private readonly Stopwatch runningTime = Stopwatch.StartNew();
    private bool freshRelease;
    private bool restarting;
    private bool pointerHeld;
    private Menu? mainMenu;
    private readonly CommanderFrame frame;
    private readonly KeyboardHelpPane keyboardHelp;
    private readonly CommandLineController commandLineController;
    public CommandLineView CommandLine { get; } = new CommandLineView().WithFeedbackId("CommanderWindow.Launching.CommandLine");
    public Grid TitleBar => frame.TitleBar;
    private readonly FileViewingController viewing;
    public FileSearchController FileSearch
    {
        get;
    }
    public GitHistoryController GitHistory
    {
        get;
    }
    private readonly ArchiveController archives;
    public FileViewerWindow? Viewer => viewing.Viewer;
    public IReadOnlyList<FileViewerWindow> Viewers => viewing.Viewers;
    public string ViewerThemeId => viewing.ThemeId;
    public event Func<Task>? ViewerThemeChanged;
    internal async Task NotifyViewerThemeChangedAsync()
    {
        if (ViewerThemeChanged != null)
            await ViewerThemeChanged();
    }
    private readonly ShellInteractionController shell;
    private readonly PanelClipboardController panelClipboard;
    private readonly PanelSourceController panelSources;
    public bool IsMenuOpen => panelSources.IsOpen || shell.IsMenuOpen || mainMenu?.IsOpen == true || viewing.IsQuickViewMenuOpen || Left.Git.IsMenuOpen || Right.Git.IsMenuOpen;
    public PanelView Left
    {
        get;
    }
    public PanelView Right
    {
        get;
    }
    public PanelView ActivePanel
    {
        get; private set;
    }
    public PanelView OppositePanel => ActivePanel == Left ? Right : Left;
    public NameDialog? ActiveDialog
    {
        get; private set;
    }
    public DirectoryNavigationDialog? ActiveNavigationDialog
    {
        get; private set;
    }
    public IReadOnlyList<Window> SessionInspectors => panelSources?.Inspectors ?? [];
    public Window? SessionInspector => SessionInspectors.LastOrDefault();
    public Control? ActiveSkillFilter => panelSources.ActiveSkillFilter;
    public bool HasOpenDialog => ActiveDialog != null || ActiveNavigationDialog != null || OperationDialog != null;
    public FavoriteDirectories Favorites { get; } = new();
    public event Func<Task>? FavoritesChanged;
    public bool IsBusy => pendingActions > 0 || Left.Session.IsLoading || Right.Session.IsLoading || Left.IsCommitMessageLoading || Right.IsCommitMessageLoading || Operations.HasPendingWork || viewing.IsBusy || panelClipboard?.IsBusy == true || shell.IsDragBusy;
    public string? LastError
    {
        get; private set;
    }
    public string StatusMessage => status.Text ?? "";
    public List<string> Trace { get; } = [];
    public FeedbackController Feedback
    {
        get;
    }
    public DirectoryUsageBook DirectoryUsage { get; } = new();
    private bool restoringVisits;
    public RestartReadiness Readiness => new(IsBusy, nameSearch.Active || pointerHeld || IsActive && CommandLine.HasFocusedDraft || Left.EditingRow != null || Right.EditingRow != null,
        HasOpenDialog || FileSearch.IsOpen || IsMenuOpen || keyboardHelp.IsVisible, Feedback.IsActive, Stopwatch.GetElapsedTime(lastInput),
        MainWindowActive: IsActive, ViewerActive: viewing.HasActiveViewer || SessionInspectors.Any(w => w.IsActive));

    private string updateText = "";
    private bool updateReady;
    public string UpdateMessage => updateMessage.Text ?? "";
    public void SetUpdateMessage(string message)
    {
        freshRelease = false;
        updateText = message;
        RefreshUpdateMessage();
    }
    internal void SetUpdateReady(bool ready)
    {
        updateReady = ready;
        RefreshUpdateMessage();
    }
    private void RefreshUpdateMessage() => updateMessage.Text = !updateReady ? updateText
        : updateText.Length == 0 ? "Update ready · Restarts when idle" : "Update ready · " + updateText;
    public void ShowUpdatedMessage()
    {
        SetUpdateMessage("Just updated · new version");
        freshRelease = true;
    }
    public void RecordActivity()
    {
        lastInput = Stopwatch.GetTimestamp();
        if (freshRelease)
            SetUpdateMessage("");
    }
    internal void EndPointerDrag()
    {
        pointerHeld = false;
        RecordActivity();
    }
    public void RefreshUptime() => UpdateUptime(runningTime.Elapsed);
    public string UptimeText { get; private set; } = "Uptime: 0 min.";
    public string ReleaseCaption => Feedback?.ReleaseId is { } release && release != "development" ? "Xcmd · " + release : "Xcmd";
    public void UpdateUptime(TimeSpan elapsed)
    {
        UptimeText = $"Uptime: {Math.Max(0, (long)elapsed.TotalMinutes)} min.";
        var title = ReleaseCaption + " · " + UptimeText;
        if (Title != title)
            Title = title;
    }
    public void SetRestarting(bool value)
    {
        restarting = value;
        IsEnabled = !value;
        foreach (var viewer in Viewers)
            viewer.IsEnabled = !value;
    }

    public CommanderWindow(IFileSystem? fileSystem = null, IExternalLauncher? externalLauncher = null, string? editorPath = null, string? archiveCacheRoot = null, IArchiveContents? archiveContents = null, ShellInteractionController? shellInteraction = null, string? claudeExecutable = null, string? comparisonExecutable = null)
        : this(fileSystem, externalLauncher, new ExternalToolPaths(editorPath, claudeExecutable, comparisonExecutable), archiveCacheRoot, archiveContents, shellInteraction, null) { }

    public CommanderWindow(IFileSystem? fileSystem, IExternalLauncher? externalLauncher, ExternalToolPaths tools, string? archiveCacheRoot,
        IArchiveContents? archiveContents, ShellInteractionController? shellInteraction, IAgentSessions? agentSessions, IAgentSkills? agentSkills = null)
    {
        var ui = new UiActions(Execute, SetStatusMessage, SetError, Trace.Add);
        shell = shellInteraction ?? new ShellInteractionController();
        archives = new ArchiveController(archiveCacheRoot, archiveContents, ui, LaunchExternalAsync,
            panel => ActivePanel == panel && !CommandLine.HasKeyboardFocus && !HasOpenDialog);
        commandLineController = new CommandLineController(CommandLine, archives.Files, ui, GetActivePanel, FocusAfterCommandEditor,
            panel => ActivePanel == panel && !HasOpenDialog && !IsMenuOpen, ResetQuickJump, LaunchExternalAsync,
            () => launchKeysHeld.Add(Key.Enter), EscapeCommandLine);
        this.externalLauncher = externalLauncher ?? new WindowsExternalLauncher();
        fileSystem ??= new LocalFileSystem();
        fileSystem = archives.Wrap(fileSystem);
        var root = new Grid().WithFeedbackId("CommanderWindow.root");
        Feedback = new FeedbackController(this, root, new FeedbackActions(Execute, SetUpdateMessage, ResetQuickJump,
            RecordActivity, () => !HasOpenDialog && !IsBusy, RestoreFeedbackFocus, LaunchExternalAsync, Trace.Add));
        viewing = new FileViewingController(this, Feedback, archives.Files, tools.Editor, tools.Comparison, ui,
            LaunchExternalAsync, OpenFileExternallyAsync);
        viewing.ViewerClosed += OnViewerClosed;
        viewing.ThemeChanged += () => Execute(NotifyViewerThemeChangedAsync);
        viewing.MissingAfterRestore += SetUpdateMessage;
        GitHistory = new GitHistoryController(this, GetActivePanel, () => OppositePanel, Activate, ui,
            () => LastError != null, CancelPanelLoads, viewing.ViewDocument);
        FileSearch = new FileSearchController(this, Feedback, Trace.Add, archiveCacheRoot);
        FileSearch.OpenRequested += ShowFileSearch;
        operationStore = fileSystem as IFileOperationStore ?? new LocalFileOperations(fileSystem);
        fileSystem = GitHistory.Wrap(fileSystem);
        var operationDialogs = new OperationDialogHost(this, Feedback, TrackOperationDialog, RecordActivity);
        decisions = new FileOperationDecisions(operationDialogs, operationStore, ui, CanShowOperationDecision, FocusAfterOperationDialog);
        Operations = new FileOperationQueue(new FileOperationRunner(operationStore, decisions.ResolveConflictAsync, decisions.ResolveErrorAsync));
        decisions.Confirmed += request => Operations.Enqueue(request);
        OperationsView = new FileOperationsView(Operations).WithFeedbackId("CommanderWindow.content");
        AttachOperationEvents();
        Title = "Xcmd";
        var fileTypes = FileTypeSettings.Bundled();
        Left = new PanelView("left", fileSystem, fileTypes).WithFeedbackId("CommanderWindow.content.2");
        Right = new PanelView("right", fileSystem, fileTypes).WithFeedbackId("CommanderWindow.content.3");
        ActivePanel = Left;
        var panels = new WorkspacePanels(Left, Right, GetActivePanel, Activate);
        nameSearch = new PanelNameSearch(panels, SetStatusMessage, () => LastError, RememberDirectory);
        var host = new WorkspaceHost(this, panels, ui, Feedback, () => HasOpenDialog, RecordActivity, nameSearch);
        var sourceActions = new PanelSourceActions(PreparePanelSource, BeginLaunchKey, RouteLocationKey,
            ViewCurrent, ViewLocalFile, LaunchExternalAsync, HideKeyboardHelp);
        panelSources = new PanelSourceController(host, sourceActions, agentSessions, agentSkills);
        panelClipboard = new PanelClipboardController(this, operationStore, Operations, [Left, Right], ui);
        AttachPanelEvents();
        shortcuts = new WindowShortcuts(this);
        frame = new CommanderFrame(this, mainMenu = shortcuts.BuildMenu(), status, updateMessage, () => ReleaseCaption, () => UptimeText);
        keyboardHelp = new KeyboardHelpPane(panels,
            ShortcutTopics.Create(shortcuts.ShortcutHelp, Feedback.Connected)).WithFeedbackId("CommanderFrame.help");
        CommandLine.Focused += () => { Left.SetActive(false); Right.SetActive(false); };
        root.Children.Add(frame.BuildLayout(Left, Right, OperationsView, CommandLine, viewing.QuickViewControl, keyboardHelp, panelSources.FilterHost));
        Content = root;
        WorkspaceGitActions.Attach(host, operationDialogs, () => GitHistory.Open(selectedItem: false), RestoreFocusAfterGitAction, LaunchExternalAsync, tools.Claude);
        var shellContext = new ShellInteractionContext(this, [Left, Right], Activate, ui, RecordActivity);
        var packing = new ZipPackingController(operationDialogs, operationStore, Operations, Execute, () => HasOpenDialog);
        shell.Attach(shellContext, packing, () => !Feedback.IsActive && !HasOpenDialog,
            () => !Feedback.IsActive && !HasOpenDialog && !IsMenuOpen, EndPointerDrag);
        frame.AttachFeedback(Feedback);
        AttachWindowEvents();
        Left.SetActive(true);
        RefreshUptime();
    }

    private void AttachPanelEvents()
    {
        OperationsView.FilesRequested += () => ActivePanel.FocusCurrent();
        foreach (var panel in new[] { Left, Right })
        {
            panel.Activated += Activate;
            panel.SkillsFilterRequested += panelSources.OpenSkillFilter;
            panel.OpenRequested += source => Execute(() => OpenCurrentAsync(source));
            panel.HistoryRequested += panel => OpenNavigation(panel, DirectoryList.History);
            panel.WorkedInDirectory += RememberDirectory;
            panel.LocationVisited += (_, current) =>
            {
                if (!restoringVisits)
                    DirectoryUsage.Seed([current]);
                if (panel == ActivePanel)
                    CommandLine.SetDirectory(ArchivePath.WorkingDirectory(current));
                GitHistory.UpdateCommands();
            };
            panel.LoadingRequested += source => { if (source == sizePanel) CancelDirectorySizes(); };
        }
    }

    private void RememberDirectory(PanelView panel)
    {
        if (!restoringVisits && !panel.ShowsSpecialSource && !panel.IsSearchResults && !panel.HasHistory)
            DirectoryUsage.RecordWork(panel.Session.DirectoryPath);
    }

    private void AttachWindowEvents()
    {
        AddHandler(PointerMovedEvent, (_, _) => { RecordActivity(); ResetQuickJump(); }, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, _) => { RecordActivity(); ResetQuickJump(); pointerHeld = true; }, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, _) => { RecordActivity(); pointerHeld = false; }, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, (_, _) => RecordActivity(), RoutingStrategies.Tunnel, handledEventsToo: true);
        Activated += (_, _) => { lastInput = Stopwatch.GetTimestamp(); viewing.RefreshQuickViewAfterActivation(); };
        AddHandler(PointerWheelChangedEvent, (_, _) => { RecordActivity(); ResetQuickJump(); }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => { pointerHeld = false; launchKeysHeld.Clear(); favoritesKeyHeld = false; viewing.ResetQuickViewKeys(); ResetQuickJump(); };
        Closing += (_, _) => { Left.LeaveSpecialSource(); Right.LeaveSpecialSource(); CancelDirectorySizes(); archives.CancelOpening(); Operations.CancelAll(); OperationDialog?.Close(); FileSearch.Close(); viewing.CloseAll(); };
        Closed += async (_, _) => { await Operations.Completion; await Task.Run(archives.Dispose); };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
    }

    public async Task InitializeAsync(string left, string right)
    {
        await Task.WhenAll(Left.LoadAccessibleAsync(left), Right.LoadAccessibleAsync(right));
        RememberDirectory(Left);
        RememberDirectory(Right);
        Activate(Left);
        Left.FocusCurrent();
    }

    public void Activate(PanelView panel)
    {
        if (ActivePanel != panel)
        {
            panelSources.CloseSkillFilter();
            keyboardHelp.HideHelp();
            viewing.CloseQuickView();
            ActivePanel.CancelRename();
            ResetQuickJump();
        }
        ActivePanel = panel;
        CommandLine.IsEnabled = !panel.ShowsSpecialSource;
        Left.SetActive(panel == Left);
        Right.SetActive(panel == Right);
        CommandLine.SetDirectory(ArchivePath.WorkingDirectory(panel.Session.DirectoryPath));
        GitHistory.UpdateCommands();
    }

    public async void Execute(Func<Task> action)
    {
        await RunActionAsync(action);
    }

    public async Task RunActionAsync(Func<Task> action)
    {
        pendingActions++;
        LastError = null;
        try
        {
            await action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            SetError(error.Message);
        }
        finally { pendingActions--; }
    }

    internal void SetError(string? error)
    {
        LastError = error;
        status.Text = error ?? "Ready";
        if (error != null)
            Trace.Add("error: " + error);
    }

    internal void SetStatusMessage(string message) => status.Text = message;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (LocationShortcuts.Favorites.IsKey(e))
            favoritesKeyHeld = true;
        if (restarting)
        {
            e.Handled = true;
            return;
        }
        if (Feedback.IsPicking)
        {
            if (e.Key == Key.Escape)
                Feedback.Cancel();
            e.Handled = true;
            return;
        }
        if (Feedback.ActiveComment != null || Feedback.ActiveNotes != null)
            return;
        if (RouteWorkspaceInput(e))
            return;
        if (HandleFavoritesShortcut(e))
        {
            e.Handled = true;
            return;
        }
        if (HasGitActionsFocus)
        {
            if (e.Key == Key.Enter && !BeginLaunchKey(e.Key))
                e.Handled = true;
            return;
        }
        if (GitHistory.CancelPending(e))
        {
            e.Handled = true;
            return;
        }
        if (Route(KeyScope.Find, e))
        {
            ResetQuickJump();
            e.Handled = true;
            return;
        }
        if (HandleFocusedInput(e))
            return;
        if (shortcuts.HandleGitKey(e))
        {
            ResetQuickJump();
            e.Handled = true;
            return;
        }
        if (ActivePanel.EditingRow != null)
        {
            HandleRenameKey(e);
            return;
        }
        if (HandleQuickViewKey(e))
        {
            e.Handled = true;
            return;
        }
        if (HandlePanelShortcut(e))
        {
            e.Handled = true;
            return;
        }
        if (nameSearch.HandleKey(e))
            return;
        if (!HandlePanelKey(e))
            return;
        Trace.Add($"key: {e.KeyModifiers}+{e.Key}; panel: {ActivePanel.Id}");
        e.Handled = true;
    }

    private bool RouteWorkspaceInput(KeyEventArgs e) =>
        IsMenuOpen || HasOpenDialog || HandleWorkspaceShortcut(KeyScope.Help, e) || keyboardHelp.RouteKey(e, SwitchPanel) || HandleWorkspaceShortcut(KeyScope.Source, e) ||
        panelSources.RouteSkillFilterKey(e) || panelSources.RouteKey(e) || RouteQuickViewInput(e) || HandleWorkspaceShortcut(KeyScope.PanelSwitch, e);

    internal bool HandleWorkspaceShortcut(KeyScope scope, KeyEventArgs e)
    {
        if (!Route(scope, e))
            return false;
        e.Handled = true;
        return true;
    }

    internal bool BeginLaunchKey(Key key) => launchKeysHeld.Add(key);

    internal void PreparePanelSource(PanelView panel)
    {
        panelSources.CloseSkillFilter();
        ResetQuickJump();
        panel.CancelRename();
        viewing.CloseQuickView();
        Activate(panel);
    }

    private bool RouteLocationKey(KeyEventArgs e) => HandleFavoritesShortcut(e) ||
        HandleWorkspaceShortcut(KeyScope.History, e) || HandleWorkspaceShortcut(KeyScope.Directory, e);

    private void HideKeyboardHelp() => keyboardHelp.HideHelp();

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        launchKeysHeld.Remove(e.Key);
        if (ReleaseFavoritesKey(e))
        {
            e.Handled = true;
            return;
        }
        if (e.Key is not (Key.LeftAlt or Key.RightAlt))
            return;
        nameSearch.ReleaseAlt();
        if (!viewing.IsQuickViewFocused)
            e.Handled = true;
    }

    private bool HandleFocusedInput(KeyEventArgs e)
    {
        if (OperationsView.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Escape)
            {
                ActivePanel.FocusCurrent();
                e.Handled = true;
            }
            return true;
        }
        if (CommandLine.HasKeyboardFocus)
        {
            if (Route(KeyScope.Directory, e) || commandLineController.HandleEditorKey(e))
                e.Handled = true;
            return true;
        }
        if (ActivePanel.HasCommitMessageFocus)
        {
            ActivePanel.HandleCommitMessageKey(e);
            return true;
        }
        return false;
    }

    private async Task OpenCurrentAsync(PanelView panel)
    {
        if (panel.ShowsAgentSessions)
        {
            await panelSources.ResumeAsync(panel);
            return;
        }
        if (panel.ShowsAgentSkills)
        {
            ViewSkill(panel);
            return;
        }
        if (panel.HasHistory)
        {
            await GitHistory.OpenCurrentAsync(panel);
            return;
        }
        if (panel.Current is not { } row)
            return;
        if (row.Entry.IsParent)
        {
            await OpenParentAsync(panel);
            return;
        }
        if (!row.Entry.IsDirectory)
            RememberDirectory(panel);
        if (!row.Entry.IsDirectory && ArchivePath.OpensOnEnter(row.Entry.FullPath))
        {
            await OpenArchiveAsync(panel);
            return;
        }
        if (!row.Entry.IsDirectory)
        {
            await OpenFileExternallyAsync(row.Entry.FullPath, panel.OperationDirectory);
            return;
        }
        await panel.LoadAsync(row.Entry.FullPath, selectName: "..");
        panel.FocusCurrent();
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (restarting || Feedback.IsActive || keyboardHelp.IsKeyboardFocusWithin || ActiveSkillFilter?.IsKeyboardFocusWithin == true)
            return;
        if (ActivePanel.EditingRow != null || HasOpenDialog || IsMenuOpen || viewing.IsQuickViewFocused || CommandLine.HasKeyboardFocus || string.IsNullOrEmpty(e.Text))
            return;
        if (ActivePanel.ShowsSpecialSource && (!ActivePanel.ShowsAgentSkills || !nameSearch.Active || !ActivePanel.IsKeyboardFocusWithin))
            return;
        if (!nameSearch.Active)
        {
            CommandLine.InsertText(e.Text);
            e.Handled = true;
            return;
        }
        nameSearch.JumpText(e.Text);
        e.Handled = true;
    }

    private void OpenCreateDirectoryDialog()
    {
        var panel = ActivePanel;
        if (panel.IsSearchResults)
        {
            SetError("Open a folder before creating a directory (Escape leaves search results).");
            return;
        }
        if (ArchivePath.IsEntry(panel.Session.DirectoryPath))
        {
            SetError(ArchivePath.ReadOnlyMessage(panel.Session.DirectoryPath, "Archives are read-only. Choose a regular folder."));
            return;
        }
        var dialog = new NameDialog(Feedback) { Background = Background }.WithFeedbackId("CommanderWindow.dialog");
        Feedback.Attach(dialog);
        ActiveDialog = dialog;
        dialog.Submitted += name => Execute(async () =>
        {
            var error = PanelRules.ValidateName(name);
            if (error != null)
            {
                dialog.Error.Text = error;
                return;
            }
            try
            {
                await panel.Session.FileSystem.CreateDirectoryAsync(panel.Session.DirectoryPath, name);
                dialog.Close();
                await panel.LoadAsync(panel.Session.DirectoryPath, selectName: name);
                panel.FocusCurrent();
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                dialog.Error.Text = failure.Message;
            }
        });
        dialog.Closed += (_, _) => { ActiveDialog = null; RecordActivity(); panel.FocusCurrent(); };
        _ = dialog.ShowDialog(this);
        dialog.Editor.Focus();
    }

    private void OpenNavigation(PanelView panel, DirectoryList initial)
    {
        if (HasOpenDialog)
            return;
        panel.CancelRename();
        ResetQuickJump();
        var current = panel.Session.DirectoryPath;
        var history = DirectoryUsage.HistoryFor(current, panel.ShowsSpecialSource);
        var suggestions = DirectoryUsage.Suggest(current, DateTimeOffset.UtcNow);
        var dialog = new DirectoryNavigationDialog(history, suggestions, Favorites, current, initial, Feedback) { Background = Background }.WithFeedbackId("CommanderWindow.dialog.2");
        Feedback.Attach(dialog);
        ActiveNavigationDialog = dialog;
        dialog.Changed += () => Execute(async () => { if (FavoritesChanged != null) await FavoritesChanged(); });
        dialog.OpenAgentSessionsRequested += () =>
        {
            dialog.Close();
            if (panel.ShowsAgentSessions && panel.AgentFilter == null)
                return;
            PreparePanelSource(panel);
            panelSources.ShowSessions(panel, null);
        };
        dialog.OpenRequested += directory => Execute(async () =>
        {
            if (dialog.IsOpening)
                return;
            dialog.SetOpening(true);
            var loaded = await panel.LoadAsync(directory, nearestExistingParent: true);
            dialog.SetOpening(false);
            if (!dialog.IsVisible)
                return;
            if (loaded)
            {
                if (panel.ShowsSpecialSource)
                {
                    panel.LeaveSpecialSource();
                    Activate(panel);
                }
                SetError(null);
                dialog.Close();
                SetStatusMessage(DirectoryNavigationDialog.OpenedMessage(directory, panel.Session.DirectoryPath));
            }
            else
                dialog.ShowError(panel.Session.Error ?? "The directory could not be opened.");
        });
        dialog.Closed += (_, _) =>
        {
            if (dialog.IsOpening)
                panel.Session.CancelLoad();
            ActiveNavigationDialog = null;
            RecordActivity();
            panel.FocusCurrent();
        };
        _ = dialog.ShowDialog(this);
        dialog.FocusSelection();
        Execute(dialog.RefreshAvailabilityAsync);
    }
}

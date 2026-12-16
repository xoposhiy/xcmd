// @implements navigate-panels, recent-locations, favorite-locations, recognize-file-types, try-local-release
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Xcmd.Core.Browsing;
using Xcmd.Core.Commands;
using Xcmd.Core.Lifecycle;
using Xcmd.Core.Sessions;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.CommandLine;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.FileOperations.Shell;
using Xcmd.Desktop.Features.Git;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Search;
using Xcmd.Desktop.Features.Viewer.Hosting;
using Xcmd.Desktop.Features.Viewer.Reading;
using Xcmd.Desktop.Workspace.Help;
using Xcmd.Desktop.Workspace.Shortcuts;
using Xcmd.Desktop.Workspace.Sources;
using Xcmd.Infrastructure.Archives;
using Xcmd.Infrastructure.ExternalTools;

namespace Xcmd.Desktop.Workspace;

using Xcmd.Desktop.Workspace.Frame;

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
    private readonly Xcmd.Desktop.Features.FileOperations.ArchiveController archives;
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


    private void AttachPanelEvents()
    {
        OperationsView.FilesRequested += () => ActivePanel.FocusCurrent();
        foreach (var panel in new[] { Left, Right })
        {
            panel.Activated += Activate;
            panel.SkillsFilterRequested += panelSources.OpenSkillFilter;
            panel.OpenRequested += source => Execute(() => OpenCurrentAsync(source));
            panel.HistoryRequested += panel => OpenNavigation(panel, Xcmd.Desktop.Features.Navigation.DirectoryList.History);
            panel.WorkedInDirectory += RememberDirectory;
            panel.LocationVisited += (_, current) =>
            {
                if (!restoringVisits)
                    DirectoryUsage.Seed([current]);
                if (panel == ActivePanel)
                    CommandLine.SetDirectory(ArchivePath.WorkingDirectory(current));
                GitHistory.UpdateCommands();
            };
            panel.LoadingRequested += directorySizes.CancelFor;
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
        Closing += (_, _) => { Left.LeaveSpecialSource(); Right.LeaveSpecialSource(); directorySizes.Cancel(); archives.CancelOpening(); Operations.CancelAll(); OperationDialog?.Close(); FileSearch.Close(); viewing.CloseAll(); };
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


}

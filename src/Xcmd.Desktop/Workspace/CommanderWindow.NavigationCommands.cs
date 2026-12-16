// @implements navigate-panels, recent-locations, favorite-locations, view-recent-agent-sessions
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Navigation;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    public DirectoryNavigationDialog? ActiveNavigationDialog
    {
        get; private set;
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
        var dialog = new DirectoryNavigationDialog(new DirectoryNavigationOptions
        {
            History = history,
            Suggestions = suggestions,
            Favorites = Favorites,
            CurrentDirectory = current,
            Initial = initial,
            Feedback = Feedback
        })
        {
            Background = Background
        }.WithFeedbackId("CommanderWindow.dialog.2");
        Feedback.Attach(dialog);
        ActiveNavigationDialog = dialog;
        AttachNavigationEvents(panel, dialog);
        _ = dialog.ShowDialog(this);
        dialog.FocusSelection();
        Execute(dialog.RefreshAvailabilityAsync);
    }

    private void AttachNavigationEvents(PanelView panel, DirectoryNavigationDialog dialog)
    {
        dialog.Changed += () => Execute(async () => { if (FavoritesChanged != null) await FavoritesChanged(); });
        dialog.OpenAgentSessionsRequested += () => OpenAgentSessions(panel, dialog);
        dialog.OpenRequested += directory => Execute(() => OpenNavigationDirectoryAsync(panel, dialog, directory));
        dialog.Closed += (_, _) => CloseNavigation(panel, dialog);
    }

    private void OpenAgentSessions(PanelView panel, DirectoryNavigationDialog dialog)
    {
        dialog.Close();
        if (panel.ShowsAgentSessions && panel.AgentFilter == null)
            return;
        PreparePanelSource(panel);
        panelSources.ShowSessions(panel, null);
    }

    private async Task OpenNavigationDirectoryAsync(PanelView panel, DirectoryNavigationDialog dialog, string directory)
    {
        if (dialog.IsOpening)
            return;
        dialog.SetOpening(true);
        var loaded = await panel.LoadNearestExistingAsync(directory);
        dialog.SetOpening(false);
        if (!dialog.IsVisible)
            return;
        if (!loaded)
        {
            dialog.ShowError(panel.Session.Error ?? "The directory could not be opened.");
            return;
        }
        if (panel.ShowsSpecialSource)
        {
            panel.LeaveSpecialSource();
            Activate(panel);
        }
        SetError(null);
        dialog.Close();
        SetStatusMessage(DirectoryNavigationDialog.OpenedMessage(directory, panel.Session.DirectoryPath));
    }

    private void CloseNavigation(PanelView panel, DirectoryNavigationDialog dialog)
    {
        if (dialog.IsOpening)
            panel.Session.CancelLoad();
        ActiveNavigationDialog = null;
        RecordActivity();
        panel.FocusCurrent();
    }
}

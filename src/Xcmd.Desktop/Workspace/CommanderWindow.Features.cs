// @implements open-search-match, search-result-panel, open-viewers, quick-view-file, compare-panel-files, report-control, browse-history, agent-session-overview, recent-locations, browse-agentic-skills
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Viewer;
using Xcmd.Desktop.Features.Search;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private void ShowFileSearch()
    {
        if (HasOpenDialog)
            return;
        var panel = ActivePanel;
        FileSearch.Show(panel.Session.DirectoryPath, dialog => ConfigureSearchDialog(panel, dialog), () => CloseSearch(panel));
    }

    private void ConfigureSearchDialog(PanelView panel, FileSearchWindow dialog)
    {
        dialog.GoRequested += result => Execute(async () =>
        {
            var entry = result.Entry;
            var directory = entry.IsDirectory ? entry.FullPath : ArchivePath.Parent(entry.FullPath)!;
            if (await panel.LoadAsync(directory, selectName: entry.IsDirectory ? null : entry.Name))
                ReturnToSearchPanel(panel, dialog);
            else
                SetError(panel.Session.Error);
        });
        dialog.ViewRequested += viewing.ViewSearchResults;
        dialog.PanelRequested += (root, results, selected) =>
        {
            panel.ShowSearchResults(root, results, selected);
            ReturnToSearchPanel(panel, dialog);
        };
    }

    private void ReturnToSearchPanel(PanelView panel, FileSearchWindow dialog)
    {
        dialog.Close();
        Activate();
        Activate(panel);
        panel.FocusCurrent();
    }

    private void CloseSearch(PanelView panel)
    {
        RecordActivity();
        if (IsActive)
            panel.FocusCurrent();
    }

    internal void ViewCurrent()
    {
        if (ActivePanel.ShowsAgentSessions)
            panelSources.Inspect(ActivePanel);
        else if (ActivePanel.ShowsAgentSkills)
            ViewSkill(ActivePanel);
        else if (ActivePanel.HasHistory)
            GitHistory.ViewCurrent();
        else if (!HasOpenDialog)
        {
            RememberFileDirectory();
            viewing.ViewCurrent(ActivePanel);
        }
    }

    private void ViewSkill(PanelView panel)
    {
        if (HasOpenDialog)
            return;
        if (panel.SelectedSkillPath is { } path)
            ViewLocalFile(path);
        else
            SetError("Select a skill to view.");
    }

    internal void ViewLocalFile(string path) => viewing.ViewFile(path);

    private void ToggleQuickView()
    {
        keyboardHelp.HideHelp();
        if (!viewing.IsQuickViewOpen)
            RememberFileDirectory();
        viewing.ToggleQuickView(ActivePanel, OppositePanel);
    }

    private Task EditCurrentAsync()
    {
        RememberFileDirectory();
        return viewing.EditCurrentAsync(ActivePanel);
    }

    private void RememberFileDirectory()
    {
        if (ActivePanel.Current is { Entry.IsDirectory: false })
            RememberDirectory(ActivePanel);
    }
    private Task CompareCurrentFilesAsync() => viewing.CompareCurrentFilesAsync(Left.Current?.Entry, Right.Current?.Entry);

    private PanelView GetActivePanel() => ActivePanel;

    private void FocusAfterCommandEditor()
    {
        Activate(ActivePanel);
        ActivePanel.FocusCurrent();
    }

    private void CancelPanelLoads()
    {
        Left.Session.CancelLoad();
        Right.Session.CancelLoad();
    }

    private void RestoreFeedbackFocus(Control? previousFocus)
    {
        if (previousFocus != null && (previousFocus == CommandLine.Editor || panelSources.IsFilterControl(previousFocus) ||
            previousFocus.FindAncestorOfType<FileViewer>(includeSelf: true) != null) && previousFocus.Focus())
            return;
        ActivePanel.FocusCurrent();
    }

    private void OnViewerClosed()
    {
        RecordActivity();
        if (IsActive)
            ActivePanel.FocusCurrent();
    }

    private void RestoreFocusAfterGitAction()
    {
        RecordActivity();
        ActivePanel.FocusCurrent(scrollIntoView: false);
    }
}

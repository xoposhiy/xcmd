// @implements navigate-panels, open-other-panel, refresh-entries, browse-archives, search-result-panel, register-shortcuts
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private bool HandlePanelKey(KeyEventArgs e)
    {
        if (PanelShortcuts.SwitchKey.IsKey(e))
        {
            SwitchPanel();
            return true;
        }
        return Route(KeyScope.History, e) || Route(KeyScope.Panel, e) || Route(KeyScope.PanelWithModifiers, e) || ActivePanel.HandleCursorKey(e);
    }

    private bool HandlePanelShortcut(KeyEventArgs e) => Route(KeyScope.Directory, e) || Route(KeyScope.CommandFocus, e) ||
        commandLineController.HandlePanelShortcut(e) || HandlePanelEscape(e);

    private bool HandlePanelEscape(KeyEventArgs e)
    {
        if (!PanelShortcuts.EscapeKey.Matches(e) || nameSearch.Active)
            return false;
        if (directorySizes.IsRunning)
        {
            directorySizes.Cancel();
            return true;
        }
        if (ActivePanel.IsSearchResults)
            Execute(ActivePanel.ExitSearchResultsAsync);
        else if (!CancelOpeningArchives())
        {
            CommandLine.Clear();
            SetError(null);
            ActivePanel.ClearMarks();
        }
        return true;
    }

    private static readonly Shortcut HomeKey = new("Ctrl+OemTilde / Ctrl+Shift+OemTilde", true, "`", "~", "ё", "Ё");

    private bool OpenDirectoryDestination(string? destination)
    {
        if (string.IsNullOrEmpty(destination))
            return false;
        var panel = ActivePanel;
        ResetQuickJump();
        Execute(async () =>
        {
            if (!await panel.LoadAsync(destination))
            {
                SetError(panel.Session.Error);
                return;
            }
            var wasShowingSpecialSource = panel.ShowsSpecialSource;
            panel.LeaveSpecialSource();
            if (panel != ActivePanel)
                return;
            if (wasShowingSpecialSource)
                Activate(panel);
            panel.FocusCurrent();
        });
        return true;
    }

    private void OpenInPanel(PanelView destination)
    {
        var source = ActivePanel;
        if (source == destination || GitHistory.TryLocateWorkingEntry(source, destination))
            return;
        Execute(async () =>
        {
            var entry = source.Current?.Entry;
            if (entry is { IsDirectory: false } && ArchivePath.OpensOnEnter(entry.FullPath))
            {
                await archives.OpenAsync(destination, entry);
                return;
            }
            var locate = source.IsSearchResults && entry != null;
            var directory = locate ? ArchivePath.Parent(entry!.FullPath)! : entry?.IsDirectory == true ? entry.FullPath : source.Session.DirectoryPath;
            if (!await destination.LoadAsync(directory, selectName: locate ? entry!.Name : null))
                SetError(destination.Session.Error);
            else
                destination.LeaveSpecialSource();
            source.FocusCurrent();
        });
    }

    private void ReloadActivePanel()
    {
        var panel = ActivePanel;
        Execute(async () =>
        {
            if (panel.IsSearchResults)
            {
                await panel.RefreshAsync(() => true, () => ActivePanel == panel);
                panel.FocusCurrent();
                return;
            }
            await panel.LoadAsync(panel.Session.DirectoryPath, preserveSelection: true);
            if (ActivePanel == panel)
                panel.FocusCurrent();
        });
    }
}

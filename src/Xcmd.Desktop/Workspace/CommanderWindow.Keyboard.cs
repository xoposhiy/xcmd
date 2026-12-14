// @implements navigate-panels, view-recent-agent-sessions, open-other-panel, sort-entries, recent-locations, favorite-locations, refresh-entries, mark-entries, rename-entry, create-folder, create-file, clipboard-transfer, delete-entries, search-result-panel, open-viewers, quick-view-file, browse-archives, open-external-tool, run-command, shell-actions, compare-panel-files, browse-history, inspect-ci-status
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    // Enter can move focus to the file panel before the key is released.
    private readonly HashSet<Key> launchKeysHeld = [];
    private bool favoritesKeyHeld;
    private bool HasGitActionsFocus => Left.Git.HasActionFocus || Right.Git.HasActionFocus;

    internal void SwitchPanel()
    {
        ResetQuickJump();
        CommandLine.Completions.Close();
        if (panelSources.FocusSkillFilter())
            return;
        Activate(OppositePanel);
        ActivePanel.FocusCurrent();
    }

    internal bool HandleFavoritesShortcut(KeyEventArgs e)
    {
        if (!Route(KeyScope.Favorites, e))
            return false;
        // The dialog can receive the release after it takes focus.
        favoritesKeyHeld = false;
        return true;
    }

    private bool ReleaseFavoritesKey(KeyEventArgs e)
    {
        if (!LocationShortcuts.Favorites.IsKey(e))
            return false;
        var sawPress = favoritesKeyHeld;
        favoritesKeyHeld = false;
        // Windows can deliver just the release if another shortcut consumes the press.
        return !sawPress && !restarting && !Feedback.IsActive && !IsMenuOpen && !HasOpenDialog
            && !viewing.IsQuickViewFocused && !keyboardHelp.IsKeyboardFocusWithin && HandleFavoritesShortcut(e);
    }

    private void EscapeCommandLine()
    {
        if (ActivePanel.HasHistory && string.IsNullOrEmpty(CommandLine.Editor.Text))
        {
            Activate(ActivePanel);
            Execute(ActivePanel.ExitHistoryAsync);
        }
        else if (ActivePanel.IsSearchResults && string.IsNullOrEmpty(CommandLine.Editor.Text))
        {
            Activate(ActivePanel);
            Execute(ActivePanel.ExitSearchResultsAsync);
        }
        else if (!CancelOpeningArchives())
        {
            CommandLine.Clear();
            SetError(null);
            Activate(ActivePanel);
            ActivePanel.ClearMarks();
        }
    }

    internal sealed partial class WindowShortcuts
    {
        internal static readonly ShortcutGroup RenameKeys = new(ShortcutCategory.Dialogs);
        internal static readonly Shortcut FinishRename = RenameKeys.Define("Enter", "Finish an inline rename");
        internal static readonly Shortcut SwitchAfterRename = RenameKeys.Define("Tab", "Finish an inline rename and switch panels");
    }

    private void HandleRenameKey(KeyEventArgs e)
    {
        if (ActivePanel.IsCommitting)
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            ActivePanel.CancelRename();
            ActivePanel.FocusCurrent();
            SetError(null);
            e.Handled = true;
        }
        else if (WindowShortcuts.FinishRename.Matches(e) || WindowShortcuts.SwitchAfterRename.Matches(e))
        {
            e.Handled = true;
            var panel = ActivePanel;
            var switchPanel = WindowShortcuts.SwitchAfterRename.Matches(e);
            Execute(() => CommitRenameAsync(panel, switchPanel));
        }
    }

    private async Task CommitRenameAsync(PanelView panel, bool switchPanel)
    {
        var failure = await panel.CommitRenameAsync();
        SetError(null);
        if (failure != null)
            decisions.ShowRenameError(failure, panel, CompleteRename);
        else
            CompleteRename();

        void CompleteRename()
        {
            if (ActivePanel != panel)
                return;
            if (switchPanel)
                Activate(OppositePanel);
            ActivePanel.FocusCurrent();
        }
    }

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
        if (directorySizes != null)
        {
            CancelDirectorySizes();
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

    private bool HandleQuickViewKey(KeyEventArgs e)
    {
        if (Route(KeyScope.QuickView, e))
            return true;
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || nameSearch.Active || directorySizes != null || !viewing.IsQuickViewOpen)
            return false;
        return CancelOpeningArchives() || viewing.CloseQuickView();
    }

    private bool RouteQuickViewInput(KeyEventArgs e)
    {
        if (Route(KeyScope.QuickViewFocus, e))
        {
            e.Handled = true;
            return true;
        }
        if (!viewing.IsQuickViewFocused)
            return false;
        e.Handled = Route(KeyScope.QuickView, e);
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

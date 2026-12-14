// @implements register-shortcuts, browse-history, inspect-commit-changes, browse-snapshot, read-diff
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Core.Repository;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    internal sealed partial class WindowShortcuts
    {
        private void RegisterGitCommands()
        {
            commands.Bind(new("Ctrl+Alt+L"), ShortcutCategory.Git, "Open the Git log for the selected file or folder", () => window.GitHistory.Open(true),
                new("Git", 1, "Log of selected file or folder", true), KeyScope.Git);
            commands.MenuOnly(new("Git", 2, "Log of current folder", true), () => window.GitHistory.Open(false));
            commands.MenuOnly(new("Git", 3, "Full snapshot of current commit", true), window.GitHistory.ShowSnapshot,
                item => window.GitHistory.RequireGitView(item, "commit", "Open a commit first."));
            commands.MenuOnly(new("Git", 4, "Changed files in current commit", true), window.GitHistory.ShowChanges,
                item => window.GitHistory.RequireGitView(item, "tree", "Open a commit snapshot first."));
            commands.Bind(new("Ctrl+Alt+D"), ShortcutCategory.Git, "Show the diff for the selected file", window.GitHistory.DiffCurrent,
                new("Git", 5, "Diff selected file", true), KeyScope.Git);
        }

        internal bool HandleGitKey(KeyEventArgs e) =>
            window.GitHistory.BlocksViewerNavigation(e.Key) || Route(KeyScope.Git, e) || HandleHistoryPanelKey(e);

        private bool HandleHistoryPanelKey(KeyEventArgs e)
        {
            if (!window.ActivePanel.HasHistory)
                return false;
            if (PanelShortcuts.EscapeKey.Matches(e))
                window.Execute(window.ActivePanel.ExitHistoryAsync);
            else if (PanelShortcuts.ViewKey.Matches(e))
                window.GitHistory.ViewCurrent();
            else
                return ReportHistoryPolicy(commands.HistoryPolicy(e));
            return true;
        }

        private bool ReportHistoryPolicy(HistoryKey policy)
        {
            switch (policy)
            {
                case HistoryKey.Sort when GitPath.IsLog(window.ActivePanel.Session.DirectoryPath):
                    window.SetStatusMessage("Git history is ordered newest first. File sorting is unchanged.");
                    return true;
                case HistoryKey.Copy:
                    window.SetError($"Copying files from Git history is not available. {PanelShortcuts.ViewKey.Keys} views the selected file.");
                    return true;
                case HistoryKey.ReadOnly:
                    window.SetError(ArchivePath.GitReadOnly);
                    return true;
                default:
                    return false;
            }
        }
    }

}

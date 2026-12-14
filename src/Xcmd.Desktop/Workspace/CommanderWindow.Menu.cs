// @implements navigate-panels, sort-entries, recent-locations, favorite-locations, readable-panels, recognize-file-types, discover-shortcuts, measure-folders, rename-entry, create-folder, create-file, transfer-entries, duplicate-entry, clipboard-transfer, delete-entries, queue-operations, find-files, search-result-panel, open-viewers, quick-view-file, browse-archives, open-external-tool, run-command, reuse-paths, compare-panel-files, browse-history, inspect-commit-changes, read-diff, report-control, keep-feedback, view-recent-agent-sessions, resume-agent-session, agent-session-overview
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    internal readonly WindowShortcuts shortcuts;
    private bool Route(KeyScope scope, KeyEventArgs e) => shortcuts.Route(scope, e);

    internal sealed partial class WindowShortcuts(CommanderWindow window)
    {
        private readonly WorkspaceCommands commands = new();
        internal bool Route(KeyScope scope, KeyEventArgs e) => commands.Route(scope, e, window.BeginLaunchKey);

        internal Menu BuildMenu()
        {
            RegisterFileCommands();
            RegisterNavigationCommands();
            RegisterViewCommands();
            RegisterGitCommands();
            RegisterHelpCommands();
            MenuItem[] Items(string group) => commands.Menu(group).Select(CreateMenuItem).ToArray();
            return new Menu
            {
                Name = "MainMenu",
                ItemsSource = new MenuItem[]
                {
                    new MenuItem { Header = "File", ItemsSource = Items("File") }.WithFeedbackId("CommanderWindow.Menu.BuildMenu"),
                    new MenuItem { Header = "Navigate", ItemsSource = Items("Navigate") }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.2"),
                    new MenuItem { Header = "Sort", ItemsSource = Items("Sort") }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.3"),
                    new MenuItem { Header = "View", ItemsSource = Items("View") }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.4"),
                    new MenuItem { Header = "Git", ItemsSource = Items("Git") }.WithFeedbackId("CommanderWindow.Menu.git"),
                    new MenuItem { Header = "Help", ItemsSource = Items("Help") }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.5")
                }
            }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.6");
        }

        private MenuItem CreateMenuItem(WorkspaceCommands.Command command)
        {
            var place = command.Menu!;
            var item = new MenuItem { Header = place.Title, InputGesture = command.Shortcut?.Gesture }.WithFeedbackId("CommanderWindow.Menu.item");
            item.Click += (_, _) =>
            {
                window.ResetQuickJump();
                if (window.ActivePanel.HasHistory && !window.ActivePanel.ShowsSpecialSource && !place.History)
                {
                    window.SetError("Git history is read-only. Close the log to use this command.");
                    return;
                }
                command.Execute();
            };
            window.GitHistory.RegisterMenuItem(item, place.History, place.Sessions);
            place.Configure?.Invoke(item);
            return item;
        }

        internal IEnumerable<ShortcutHelp> ShortcutHelp => [.. commands.Help, NameSearchHelp, .. RenameKeys.Entries];

        private void RegisterHelpCommands()
        {
            commands.Bind(new("Ctrl+H", matchPhysical: true), ShortcutCategory.Help, "Search keyboard shortcuts in the other panel", () =>
            {
                window.panelSources.CloseSkillFilter(restoreFocus: true);
                window.keyboardHelp.Toggle(window.CommandLine, window.viewing.QuickViewControl, window.ResetQuickJump);
            },
                new("Help", 1, "Keyboard help", true, true), KeyScope.Help, once: true);
            commands.Help.Add(new(ShortcutCategory.Help, KeyboardHelpPane.Dismiss.Keys, "Close keyboard help"));
            var report = window.Feedback.ReportKey;
            if (window.Feedback.Connected)
                commands.Help.Add(new(ShortcutCategory.Help, report.Keys, "Report a problem with a control"));
            else
            {
                commands.Bind(report, ShortcutCategory.Help, "Report a problem with a control", () => window.Feedback.Begin(),
                    new("Help", 2, "Comment on an element", true, true), KeyScope.Feedback);
                commands.MenuOnly(new("Help", 3, "Refinement list", true, true), () => window.Feedback.ShowNotes());
            }
        }
    }

    private void OpenParent()
    {
        var panel = ActivePanel;
        Execute(() => OpenParentAsync(panel));
    }

    private static async Task OpenParentAsync(PanelView panel)
    {
        if (panel.HasHistory)
        {
            await panel.BackHistoryAsync();
            return;
        }
        if (panel.IsSearchResults)
        {
            await panel.ExitSearchResultsAsync();
            return;
        }
        var directory = panel.Session.DirectoryPath;
        var parent = PanelRules.ParentEntry(directory);
        if (parent == null)
            return;
        await panel.LoadAsync(parent.FullPath, selectName: PanelRules.ParentCursorName(directory));
        panel.FocusCurrent();
    }
}

// @implements register-shortcuts, navigate-panels, open-other-panel, sort-entries, refresh-entries, browse-archives, recent-locations, favorite-locations, run-command, view-recent-agent-sessions, measure-folders, browse-agentic-skills
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.CommandLine;
using Xcmd.Desktop.Features.Navigation;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    internal static readonly Shortcut SwitchKey = new("Tab / Shift+Tab");
    internal static readonly Shortcut OpenKey = new("Enter");
    private static readonly Shortcut ParentKey = new("Ctrl+PageUp / Back");

    internal sealed partial class WindowShortcuts
    {
        private void RegisterNavigationCommands()
        {
            const string chooseSource = "Choose a drive, agent sessions, or Agentic Skills for a panel";
            commands.Bind(new("Alt+F1"), ShortcutCategory.Panels, chooseSource, () => window.panelSources.ChoosePanelSource(window.Left), new("Navigate", 1, "Choose left panel source", true, true), KeyScope.Source);
            commands.Bind(new("Alt+F2"), ShortcutCategory.Panels, chooseSource, () => window.panelSources.ChoosePanelSource(window.Right), new("Navigate", 2, "Choose right panel source", true, true), KeyScope.Source);
            commands.Bind(ParentKey, ShortcutCategory.Panels, "Open the parent folder", window.OpenParent, new("Navigate", 3, "Parent directory", true), KeyScope.PanelWithModifiers);
            commands.Bind(HomeKey, ShortcutCategory.Panels, "Go to the home folder", () => window.OpenDirectoryDestination(PanelView.HomeDirectory), new("Navigate", 4, "Home folder", Sessions: true), KeyScope.Directory);
            commands.Bind(new("Ctrl+OemBackslash", matchPhysical: true), ShortcutCategory.Panels, "Go to the drive root",
                () => window.OpenDirectoryDestination(Path.GetPathRoot(ArchivePath.PhysicalFile(window.ActivePanel.Session.DirectoryPath))), new("Navigate", 5, "Drive root", Sessions: true), KeyScope.Directory);
            commands.Bind(new("Ctrl+PageDown"), ShortcutCategory.Archives, "Try opening a file as an archive, including installers and Office files",
                () => window.Execute(() => window.OpenArchiveAsync(window.ActivePanel)), new("Navigate", 6, "Open as archive"), KeyScope.PanelWithModifiers);
            commands.Bind(LocationShortcuts.History, ShortcutCategory.History, "Open recent folders", () => window.OpenNavigation(window.ActivePanel, DirectoryList.History), new("Navigate", 7, "Go to directory"), KeyScope.History);
            commands.Bind(LocationShortcuts.Favorites, ShortcutCategory.History, "Open favorite directories", () => window.OpenNavigation(window.ActivePanel, DirectoryList.Favorites), new("Navigate", 8, "Favorite directories"), KeyScope.Favorites);
            commands.Bind(SwitchKey, ShortcutCategory.Panels, "Switch panels. If keyboard help is open, close it and focus the panel it covered",
                window.SwitchPanel, new("Navigate", 9, "Switch panel", true, true), KeyScope.PanelSwitch, when: () => window.ActivePanel.EditingRow == null);
            commands.Bind(CommandLineController.FocusKey, ShortcutCategory.Command, "Focus the command line from the file list. Typing starts a command",
                window.CommandLine.FocusCommand, new("Navigate", 10, "Focus command line", true), KeyScope.CommandFocus);
            commands.Bind(PanelShortcuts.LocateLeft, ShortcutCategory.Panels, "Open the selected location in the left panel", () => window.OpenInPanel(window.Left), scope: KeyScope.PanelWithModifiers);
            commands.Bind(PanelShortcuts.LocateRight, ShortcutCategory.Panels, "Open the selected location in the right panel", () => window.OpenInPanel(window.Right), scope: KeyScope.PanelWithModifiers);
            var locateKeys = PanelShortcuts.LocateLeft.Keys + " / " + PanelShortcuts.LocateRight.Keys;
            commands.Help.Add(new(ShortcutCategory.Search, locateKeys, "Locate a panel result in the other panel"));
            commands.Help.Add(new(ShortcutCategory.Git, locateKeys, "Locate the entry on disk in the other panel"));
            commands.Help.Add(new(ShortcutCategory.Sessions, locateKeys, "Open the session’s project in the other panel"));
            commands.Help.Add(new(ShortcutCategory.Skills, locateKeys, "Locate the skill’s instructions in the other panel"));
            commands.Help.Add(WindowShortcuts.NameSearchHelp with { Topic = ShortcutCategory.Skills, Description = "Find a skill by name. Use ↑ or ↓ to visit other matches" });
            commands.Help.Add(new(ShortcutCategory.Skills, PanelShortcuts.FindKey.Keys, "Open or close live filters in the other panel"));
            commands.Help.Add(new(ShortcutCategory.Skills, PanelShortcuts.ViewKey.Keys + " / " + OpenKey.Keys, "Read the skill’s instructions"));
            commands.Help.Add(new(ShortcutCategory.Skills, PanelShortcuts.RefreshKey.Keys, "Find installed skills again"));
            commands.Help.Add(new(ShortcutCategory.Skills, PanelShortcuts.EscapeKey.Keys, "Clear the skill filter or return to the file panel"));
            commands.Help.Add(new(ShortcutCategory.Search, PanelShortcuts.RefreshKey.Keys, "Refresh the results panel"));
            commands.Help.Add(new(ShortcutCategory.Git, PanelShortcuts.RefreshKey.Keys, "Refresh the log or snapshot"));
            commands.Help.Add(new(ShortcutCategory.Archives, ParentKey.Keys, "Go up one level or leave the archive"));
            commands.Help.Add(new(ShortcutCategory.Git, ParentKey.Keys + " / " + PanelShortcuts.EscapeKey.Keys, "Go back one level or return to the original folder"));
            commands.Help.Add(new(ShortcutCategory.Selection, PanelShortcuts.EscapeKey.Keys, "Clear file marks and the command draft"));
            commands.Help.Add(new(ShortcutCategory.Search, PanelShortcuts.EscapeKey.Keys, "Leave the results panel"));
            commands.Bind(PanelShortcuts.RefreshKey, ShortcutCategory.Panels, "Refresh the active panel", window.ReloadActivePanel, scope: KeyScope.PanelWithModifiers);
        }

        private void RegisterViewCommands()
        {
            Sort("Ctrl+F3", "Name", SortField.Name, 1);
            Sort("Ctrl+F4", "Type", SortField.Extension, 2);
            Sort("Ctrl+F6", "Size", SortField.Size, 3);
            Sort("Ctrl+F5", "Modified", SortField.Modified, 4);
            commands.MenuOnly(new("View", 1, "Reset column widths", true), () => window.ActivePanel.ResetColumns());
            commands.MenuOnly(new("View", 2, "Reload file colors"), () => window.Execute(window.ReloadFileTypesAsync));
            RegisterSizeCommands();
            commands.MenuOnly(new("View", 4, "File operation history", true, true), window.OperationsView.ToggleDetails, item =>
            {
                item.IsVisible = window.Operations.Jobs.Count > 0;
                window.Operations.Changed += () => item.IsVisible = window.Operations.Jobs.Count > 0;
            });
            commands.Bind(Features.Viewer.Reading.ReaderKeys.QuickViewFocus, ShortcutCategory.Reader, "Switch focus between Quick View and the file list", () =>
            {
                window.CommandLine.Completions.Close();
                window.viewing.SwitchQuickViewFocus();
            }, scope: KeyScope.QuickViewFocus, once: true, when: () => window.viewing.IsQuickViewOpen && window.ActivePanel.EditingRow == null);
        }

        private void Sort(string keys, string title, SortField field, int order) =>
            commands.Bind(new(keys), ShortcutCategory.Selection, "Sort by " + field.ToString().ToLowerInvariant(),
                () => { window.ActivePanel.SortBy(field); window.ActivePanel.FocusCurrent(); }, new("Sort", order, title, true, KeyPolicy: HistoryKey.Sort, Configure: window.GitHistory.MarkSort), KeyScope.PanelWithModifiers);
    }

}

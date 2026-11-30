// @implements NavigatePanels, SortEntries, RecentLocations, FavoriteLocations, ReadablePanels, RecognizeFileTypes, DiscoverShortcuts, MeasureFolders, RenameEntry, CreateFolder, CreateFile, TransferEntries, DuplicateEntry, ClipboardTransfer, DeleteEntries, QueueOperations, FindFiles, SearchResultPanel, OpenViewers, QuickViewFile, BrowseArchives, OpenExternalTool, RunCommand, ReusePaths, ComparePanelFiles, BrowseHistory, InspectCommitChanges, ReadDiff, ReportControl, KeepFeedback, ViewRecentAgentSessions, ResumeAgentSession, InspectAgentSession
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core;
using Xcmd.Desktop.Features.Navigation;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private Menu BuildMenu()
    {
        MenuItem Item(string title, Action action, KeyGesture? gesture = null, bool historyAllowed = false, bool sessionsAllowed = false)
        {
            var item = new MenuItem { Header = title, InputGesture = gesture }.WithFeedbackId("CommanderWindow.Menu.item");
            item.Click += (_, _) =>
            {
                ResetQuickJump();
                if (ActivePanel.HasHistory && !historyAllowed) { SetError("Git history is read-only. Close the log to use this command."); return; }
                action();
            };
            GitHistory.RegisterMenuItem(item, historyAllowed, sessionsAllowed);
            return item;
        }
        MenuItem Sort(string title, SortField field)
        {
            var item = Item(title, () => { ActivePanel.SortBy(field); ActivePanel.FocusCurrent(); }, historyAllowed: true);
            GitHistory.MarkSort(item); return item;
        }
        MenuItem Changes()
        {
            var item = Item("Changed files in current commit", GitHistory.ShowChanges, historyAllowed: true);
            GitHistory.MarkChanges(item); return item;
        }
        var operationHistory = Item("File operation history", OperationsView.ToggleDetails, historyAllowed: true, sessionsAllowed: true);
        operationHistory.IsVisible = Operations.Jobs.Count > 0;
        Operations.Changed += () => operationHistory.IsVisible = Operations.Jobs.Count > 0;
        return new Menu
        {
            Name = "MainMenu",
            ItemsSource = new MenuItem[]
            {
                new MenuItem() { Header = "File", ItemsSource = (MenuItem[])
                [
                    Item("View file, commit or session", ViewCurrent, new(Key.F3), historyAllowed: true, sessionsAllowed: true),
                    Item("Quick view in other panel", ToggleQuickView, new(Key.Q, KeyModifiers.Control)),
                    Item("Find files", FileSearch.Open, new(Key.F7, KeyModifiers.Alt)),
                    Item("Edit in Notepad++", () => Execute(EditCurrentAsync), new(Key.F4)),
                    Item("Compare files in VS Code", () => Execute(CompareCurrentFilesAsync), new(Key.C, KeyModifiers.Control | KeyModifiers.Shift), historyAllowed: true),
                    Item("New file and edit", OpenCreateFileDialog, new(Key.F4, KeyModifiers.Shift)),
                    Item("New folder", OpenCreateDirectoryDialog, new(Key.F7)),
                    Item("Rename", RenameCurrent, new(Key.F6, KeyModifiers.Shift)),
                    Item("Copy", () => panelClipboard.Copy(SelectedOperationEntries(), cut: false), new(Key.C, KeyModifiers.Control)),
                    Item("Cut", () => panelClipboard.Copy(SelectedOperationEntries(), cut: true), new(Key.X, KeyModifiers.Control)),
                    Item("Paste into current folder", () => panelClipboard.Paste(ActivePanel), new(Key.V, KeyModifiers.Control)),
                    Item("Copy full path", () => panelClipboard.CopyPath(ActivePanel.Current)),
                    .. TransferCommands.Select(command => Item(command.MenuLabel, () => command.Execute(this), command.Gesture)),
                    Item("Move to Recycle Bin", () => DeleteSelected(false), new(Key.F8)),
                    Item("Delete permanently", () => DeleteSelected(true), new(Key.Delete, KeyModifiers.Shift)),
                    Item("Open", () => Execute(() => OpenCurrentAsync(ActivePanel)), new(Key.Enter), historyAllowed: true, sessionsAllowed: true),
                    Item("Open with Windows", OpenWithWindows), Item("Exit", Close, historyAllowed: true, sessionsAllowed: true)
                ] }.WithFeedbackId("CommanderWindow.Menu.BuildMenu"),
                new MenuItem() { Header = "Navigate", ItemsSource = new MenuItem[]
                {
                    Item("Choose left panel source", () => panelSources.ChoosePanelSource(Left), new(Key.F1, KeyModifiers.Alt), historyAllowed: true, sessionsAllowed: true),
                    Item("Choose right panel source", () => panelSources.ChoosePanelSource(Right), new(Key.F2, KeyModifiers.Alt), historyAllowed: true, sessionsAllowed: true),
                    Item("Parent directory", OpenParent, new(Key.PageUp, KeyModifiers.Control), historyAllowed: true),
                    Item("Home folder", () => OpenDirectoryDestination(PanelView.HomeDirectory), new(Key.OemTilde, KeyModifiers.Control)),
                    Item("Drive root", () => OpenDirectoryDestination(Path.GetPathRoot(ArchivePath.PhysicalFile(ActivePanel.Session.DirectoryPath))), new(Key.OemBackslash, KeyModifiers.Control)),
                    Item("Open as archive", () => Execute(() => OpenArchiveAsync(ActivePanel)), new(Key.PageDown, KeyModifiers.Control)),
                    Item("Go to directory", () => OpenNavigation(ActivePanel, DirectoryList.History), new(Key.Down, KeyModifiers.Alt)),
                    Item("Favorite directories", () => OpenNavigation(ActivePanel, DirectoryList.Favorites), new(Key.D, KeyModifiers.Control)),
                    Item("Switch panel", () => { Activate(OppositePanel); ActivePanel.FocusCurrent(); }, new(Key.Tab), historyAllowed: true, sessionsAllowed: true),
                    Item("Focus command line", () => CommandLine.FocusCommand(), new(Key.L, KeyModifiers.Control), historyAllowed: true)
                } }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.2"),
                new MenuItem() { Header = "Sort", ItemsSource = new[] { Sort("Name", SortField.Name), Sort("Type", SortField.Extension), Sort("Size", SortField.Size), Sort("Modified", SortField.Modified) } }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.3"),
                new MenuItem() { Header = "View", ItemsSource = new[]
                {
                    Item("Reset column widths", () => ActivePanel.ResetColumns(), historyAllowed: true), Item("Reload file colors", () => Execute(ReloadFileTypesAsync)),
                    Item("Calculate folder sizes", () => Execute(CalculateDirectorySizesAsync), new(Key.Enter, KeyModifiers.Alt | KeyModifiers.Shift)),
                    operationHistory
                } }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.4"),
                new MenuItem() { Header = "Git", ItemsSource = new MenuItem[]
                {
                    Item("Log of selected file or folder", () => GitHistory.Open(selectedItem: true), new(Key.L, KeyModifiers.Control | KeyModifiers.Alt), historyAllowed: true),
                    Item("Log of current folder", () => GitHistory.Open(selectedItem: false), historyAllowed: true),
                    Changes(),
                    Item("Diff selected file", GitHistory.DiffCurrent, new(Key.D, KeyModifiers.Control | KeyModifiers.Alt), historyAllowed: true)
                } }.WithFeedbackId("CommanderWindow.Menu.git"),
                new MenuItem() { Header = "Help", ItemsSource = (MenuItem[])
                [
                    Item("Keyboard help", () => keyboardHelp.Toggle(), new(Key.H, KeyModifiers.Control), historyAllowed: true, sessionsAllowed: true),
                    .. Feedback.Connected ? Array.Empty<MenuItem>() : new[]
                    {
                        Item("Comment on an element", () => Feedback.Begin(), new(Key.F12), historyAllowed: true, sessionsAllowed: true),
                        Item("Refinement list", () => Feedback.ShowNotes(), historyAllowed: true, sessionsAllowed: true)
                    }
                ] }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.5")
            }
        }.WithFeedbackId("CommanderWindow.Menu.BuildMenu.6");
    }

    private void OpenParent()
    {
        var panel = ActivePanel;
        Execute(() => OpenParentAsync(panel));
    }

    private static async Task OpenParentAsync(PanelView panel)
    {
        if (panel.HasHistory) { await panel.BackHistoryAsync(); return; }
        if (panel.IsSearchResults) { await panel.ExitSearchResultsAsync(); return; }
        var directory = panel.Session.DirectoryPath;
        var parent = PanelRules.ParentEntry(directory);
        if (parent == null) return;
        await panel.LoadAsync(parent.FullPath, selectName: PanelRules.ParentCursorName(directory));
        panel.FocusCurrent();
    }
}

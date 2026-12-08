// @implements transfer-entries, duplicate-entry, discover-shortcuts, create-file, create-folder, clipboard-transfer, delete-entries, rename-entry, compare-panel-files, open-external-tool, shell-actions, find-files, open-viewers, quick-view-file, browse-archives, register-shortcuts
using Avalonia.Input;
using Xcmd.Core;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    internal sealed partial class WindowShortcuts
    {
        private void RegisterFileCommands()
        {
            commands.Bind(PanelShortcuts.ViewKey, ShortcutCategory.Files, "View the file in a window", window.ViewCurrent, new("File", 1, "View file, commit or session", true, true));
            commands.Bind(Features.Viewer.FileViewer.QuickViewToggle, ShortcutCategory.Files, "Preview the file in the other panel", window.ToggleQuickView,
                new("File", 2, "Quick view in other panel"), KeyScope.QuickView, once: true);
            commands.Bind(PanelShortcuts.FindKey, ShortcutCategory.Search, "Find files by name, contents or both", window.FileSearch.Open, new("File", 3, "Find files"), KeyScope.Find);
            commands.Bind(new("F4"), ShortcutCategory.Files, "Edit the file in Notepad++", () => window.Execute(window.EditCurrentAsync), new("File", 4, "Edit in Notepad++", KeyPolicy: HistoryKey.ReadOnly), once: true);
            commands.Bind(new("Ctrl+Shift+C"), ShortcutCategory.Files, "Compare files in VS Code", () => window.Execute(window.CompareCurrentFilesAsync),
                new("File", 5, "Compare files in VS Code", true), once: true, when: FileListFocused);
            commands.Bind(new("Shift+F4"), ShortcutCategory.Files, "Create a new file to edit", window.OpenCreateFileDialog, new("File", 6, "New file and edit", KeyPolicy: HistoryKey.ReadOnly));
            commands.Bind(new("F7"), ShortcutCategory.Files, "Create a folder", window.OpenCreateDirectoryDialog, new("File", 7, "New folder", KeyPolicy: HistoryKey.ReadOnly), KeyScope.PanelWithModifiers);
            commands.Bind(new("Shift+F6"), ShortcutCategory.Files, "Rename the selected file or folder", window.RenameCurrent, new("File", 8, "Rename", KeyPolicy: HistoryKey.ReadOnly), KeyScope.PanelWithModifiers);
            commands.Help.Add(new(ShortcutCategory.Archives, PanelShortcuts.ViewKey.Keys, "Read the archive contents report or view a member"));
            commands.Help.Add(new(ShortcutCategory.Git, PanelShortcuts.ViewKey.Keys, "Read commit details or view the selected file’s changes"));
            commands.Help.Add(new(ShortcutCategory.Git, OpenKey.Keys, "List changed files in the selected commit or working tree"));
            commands.Help.Add(new(ShortcutCategory.Sessions, PanelShortcuts.ViewKey.Keys, "Open the session inspector"));
            commands.Help.Add(new(ShortcutCategory.Sessions, PanelShortcuts.LegacyInspectorKey.Keys, "Open the Legacy Session Inspector"));
            commands.Help.Add(new(ShortcutCategory.Sessions, OpenKey.Keys, "Resume the selected session"));
            RegisterClipboardCommands();
            Transfer("F5", "Copy to other panel", 13, FileOperationKind.Copy);
            Transfer("Shift+F5", "Copy in this panel", 14, FileOperationKind.Copy, samePanel: true);
            Transfer("F6", "Move to other panel", 15, FileOperationKind.Move);
            commands.Bind(new("F8 / Delete"), ShortcutCategory.Transfers, "Move files to the Recycle Bin", () => window.DeleteSelected(false), new("File", 16, "Move to Recycle Bin", KeyPolicy: HistoryKey.ReadOnly), once: true);
            commands.Bind(new("Shift+Delete / Shift+F8"), ShortcutCategory.Transfers, "Delete files permanently", () => window.DeleteSelected(true), new("File", 17, "Delete permanently", KeyPolicy: HistoryKey.ReadOnly), once: true);
            commands.Bind(OpenKey, ShortcutCategory.Archives, "Browse a recognized archive or nested archive", () => window.Execute(() => window.OpenCurrentAsync(window.ActivePanel)),
                new("File", 18, "Open", true, true), KeyScope.PanelWithModifiers, once: true);
            commands.MenuOnly(new("File", 19, "Open with Windows"), window.OpenWithWindows);
            commands.MenuOnly(new("File", 20, "Exit", true, true), window.Close);
            commands.Bind(new("Shift+F10 / Ctrl+Down"), ShortcutCategory.Files, "Open the Windows context menu. Shift+right-click shows extended actions",
                () => window.shell.OpenCurrentMenu(window.ActivePanel), once: true, when: FileListFocused);
            commands.Bind(new("Alt+Enter"), ShortcutCategory.Files, "Show Windows file properties", () => window.shell.OpenFileProperties(window.ActivePanel), once: true);
        }

        private void Transfer(string keys, string title, int order, FileOperationKind kind, bool samePanel = false)
        {
            var shortcut = new Shortcut(keys);
            commands.Bind(shortcut, ShortcutCategory.Transfers, title, () => window.TransferSelected(kind, samePanel), new("File", order, title, KeyPolicy: HistoryKey.ReadOnly), once: true);
            if (kind == FileOperationKind.Copy && !samePanel) commands.Help.Add(new(ShortcutCategory.Archives, shortcut.Keys, "Extract the selected members to the other panel"));
        }

        private bool FileListFocused() => window.ActivePanel.Table.IsKeyboardFocusWithin;

        private void RegisterClipboardCommands()
        {
            commands.Bind(new("Ctrl+C"), ShortcutCategory.Transfers, "Copy the selected files to the clipboard", () => window.panelClipboard.Copy(window.SelectedOperationEntries(), false), new("File", 9, "Copy", KeyPolicy: HistoryKey.Copy), when: FileListFocused);
            commands.Bind(new("Ctrl+X"), ShortcutCategory.Transfers, "Cut the selected files to the clipboard", () => window.panelClipboard.Copy(window.SelectedOperationEntries(), true), new("File", 10, "Cut", KeyPolicy: HistoryKey.ReadOnly), when: FileListFocused);
            commands.Bind(new("Ctrl+V"), ShortcutCategory.Transfers, "Paste files into the current folder", () => window.panelClipboard.Paste(window.ActivePanel), new("File", 11, "Paste into current folder", KeyPolicy: HistoryKey.ReadOnly), when: FileListFocused);
            commands.MenuOnly(new("File", 12, "Copy full path"), () => window.panelClipboard.CopyPath(window.ActivePanel.Current));
        }
    }

}

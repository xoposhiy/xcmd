// @implements transfer-entries, duplicate-entry, discover-shortcuts, create-file, create-folder, clipboard-transfer, delete-entries, rename-entry, compare-panel-files, open-external-tool, shell-actions, find-files, open-viewers, quick-view-file, browse-archives, register-shortcuts
using Xcmd.Core.Transfers;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private async Task OpenCurrentAsync(PanelView panel)
    {
        if (panel.ShowsAgentSessions)
        {
            await panelSources.ResumeAsync(panel);
            return;
        }
        if (panel.ShowsAgentSkills)
        {
            ViewSkill(panel);
            return;
        }
        if (panel.HasHistory)
        {
            await GitHistory.OpenCurrentAsync(panel);
            return;
        }
        await OpenCurrentEntryAsync(panel);
    }

    private async Task OpenCurrentEntryAsync(PanelView panel)
    {
        if (panel.Current is not { } row)
            return;
        var entry = row.Entry;
        if (entry.IsParent)
        {
            await OpenParentAsync(panel);
            return;
        }
        if (entry.IsDirectory)
        {
            await panel.LoadAsync(entry.FullPath, selectName: "..");
            panel.FocusCurrent();
            return;
        }
        RememberDirectory(panel);
        if (ArchivePath.OpensOnEnter(entry.FullPath))
        {
            await OpenArchiveAsync(panel);
            return;
        }
        await OpenFileExternallyAsync(entry.FullPath, panel.OperationDirectory);
    }

    private void RegisterFileCommands()
    {
        RegisterFileOpenCommands();
        RegisterClipboardCommands();
        RegisterFileOperationCommands();
    }

    private void RegisterFileOpenCommands()
    {
        RegisterFileDisplayCommands();
        RegisterFileSearchCommand();
        RegisterFileEditCommands();
        RegisterFileCreationCommands();
        RegisterFileCommandHelp();
    }

    private void RegisterFileDisplayCommands()
    {
        commands.Bind(PanelShortcuts.ViewKey, ShortcutCategory.Files, "View the file in a window", ViewCurrent,
            new()
            {
                Menu = new("File", 1, "View file, commit or session", true, true)
            });
        commands.Bind(Features.Viewer.FileViewer.QuickViewToggle, ShortcutCategory.Files, "Preview the file in the other panel", ToggleQuickView,
            new()
            {
                Menu = new("File", 2, "Quick view in other panel"),
                Scope = KeyScope.QuickView,
                Once = true
            });
    }

    private void RegisterFileSearchCommand()
    {
        commands.Bind(PanelShortcuts.FindKey, ShortcutCategory.Search, "Find files by name, contents or both", FileSearch.Open,
        new()
        {
            Menu = new("File", 3, "Find files"),
            Scope = KeyScope.Find
        });
    }

    private void RegisterFileEditCommands()
    {
        commands.Bind(new("F4"), ShortcutCategory.Files, "Edit the file in Notepad++", () => Execute(EditCurrentAsync),
        new()
        {
            Menu = new("File", 4, "Edit in Notepad++", KeyPolicy: HistoryKey.ReadOnly),
            Once = true
        });
        commands.Bind(new("Ctrl+Shift+C"), ShortcutCategory.Files, "Compare files in VS Code", () => Execute(CompareCurrentFilesAsync),
            new()
            {
                Menu = new("File", 5, "Compare files in VS Code", true),
                Once = true,
                When = FileListFocused
            });
    }

    private void RegisterFileCreationCommands()
    {
        commands.Bind(new("Shift+F4"), ShortcutCategory.Files, "Create a new file to edit", OpenCreateFileDialog,
            new()
            {
                Menu = new("File", 6, "New file and edit", KeyPolicy: HistoryKey.ReadOnly)
            });
        commands.Bind(new("F7"), ShortcutCategory.Files, "Create a folder", OpenCreateDirectoryDialog,
            new()
            {
                Menu = new("File", 7, "New folder", KeyPolicy: HistoryKey.ReadOnly),
                Scope = KeyScope.PanelWithModifiers
            });
        commands.Bind(new("Shift+F6"), ShortcutCategory.Files, "Rename the selected file or folder", RenameCurrent,
            new()
            {
                Menu = new("File", 8, "Rename", KeyPolicy: HistoryKey.ReadOnly),
                Scope = KeyScope.PanelWithModifiers
            });
    }

    private void RegisterFileCommandHelp()
    {
        commands.Help.Add(new(ShortcutCategory.Archives, PanelShortcuts.ViewKey.Keys, "Read the archive contents report or view a member"));
        commands.Help.Add(new(ShortcutCategory.Git, PanelShortcuts.ViewKey.Keys, "Read commit details or view the selected file’s changes"));
        commands.Help.Add(new(ShortcutCategory.Git, PanelShortcuts.OpenKey.Keys, "List changed files in the selected commit or working tree"));
        commands.Help.Add(new(ShortcutCategory.Sessions, PanelShortcuts.ViewKey.Keys, "Open the session inspector"));
        commands.Help.Add(new(ShortcutCategory.Sessions, PanelShortcuts.OpenKey.Keys, "Resume the selected session"));
    }

    private void RegisterFileOperationCommands()
    {
        Transfer(("F5", "Copy to other panel", 13, FileOperationKind.Copy, false));
        Transfer(("Shift+F5", "Copy in this panel", 14, FileOperationKind.Copy, true));
        Transfer(("F6", "Move to other panel", 15, FileOperationKind.Move, false));
        commands.Bind(new("F8 / Delete"), ShortcutCategory.Transfers, "Move files to the Recycle Bin", () => DeleteSelected(false),
            new()
            {
                Menu = new("File", 16, "Move to Recycle Bin", KeyPolicy: HistoryKey.ReadOnly),
                Once = true
            });
        commands.Bind(new("Shift+Delete / Shift+F8"), ShortcutCategory.Transfers, "Delete files permanently", () => DeleteSelected(true),
            new()
            {
                Menu = new("File", 17, "Delete permanently", KeyPolicy: HistoryKey.ReadOnly),
                Once = true
            });
        commands.Bind(PanelShortcuts.OpenKey, ShortcutCategory.Archives, "Browse a recognized archive or nested archive", () => Execute(() => OpenCurrentAsync(ActivePanel)),
            new()
            {
                Menu = new("File", 18, "Open", true, true),
                Scope = KeyScope.PanelWithModifiers,
                Once = true
            });
        commands.MenuOnly(new("File", 19, "Open with Windows"), OpenWithWindows);
        commands.MenuOnly(new("File", 20, "Exit", true, true), Close);
        commands.Bind(new("Shift+F10 / Ctrl+Down"), ShortcutCategory.Files, "Open the Windows context menu. Shift+right-click shows extended actions",
            () => shell.OpenCurrentMenu(ActivePanel), new()
            {
                Once = true,
                When = FileListFocused
            });
        commands.Bind(new("Alt+Enter"), ShortcutCategory.Files, "Show Windows file properties", () => shell.OpenFileProperties(ActivePanel),
            new()
            {
                Once = true
            });
    }

    private void Transfer((string Keys, string Title, int Order, FileOperationKind Kind, bool SamePanel) command)
    {
        var shortcut = new Shortcut(command.Keys);
        commands.Bind(shortcut, ShortcutCategory.Transfers, command.Title, () => TransferSelected(command.Kind, command.SamePanel),
            new()
            {
                Menu = new("File", command.Order, command.Title, KeyPolicy: HistoryKey.ReadOnly),
                Once = true
            });
        if (command.Kind == FileOperationKind.Copy && !command.SamePanel)
            commands.Help.Add(new(ShortcutCategory.Archives, shortcut.Keys, "Extract the selected members to the other panel"));
    }

    private bool FileListFocused() => ActivePanel.Table.IsKeyboardFocusWithin;

    private void RegisterClipboardCommands()
    {
        commands.Bind(new("Ctrl+C"), ShortcutCategory.Transfers, "Copy the selected files to the clipboard", () => panelClipboard.Copy(SelectedOperationEntries(), false),
            new()
            {
                Menu = new("File", 9, "Copy", KeyPolicy: HistoryKey.Copy),
                When = FileListFocused
            });
        commands.Bind(new("Ctrl+X"), ShortcutCategory.Transfers, "Cut the selected files to the clipboard", () => panelClipboard.Copy(SelectedOperationEntries(), true),
            new()
            {
                Menu = new("File", 10, "Cut", KeyPolicy: HistoryKey.ReadOnly),
                When = FileListFocused
            });
        commands.Bind(new("Ctrl+V"), ShortcutCategory.Transfers, "Paste files into the current folder", () => panelClipboard.Paste(ActivePanel),
            new()
            {
                Menu = new("File", 11, "Paste into current folder", KeyPolicy: HistoryKey.ReadOnly),
                When = FileListFocused
            });
        commands.MenuOnly(new("File", 12, "Copy full path"), () => panelClipboard.CopyPath(ActivePanel.Current));
    }
}

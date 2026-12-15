// @implements run-command, command-history, complete-command, reuse-paths, search-result-panel, keyboard-layouts
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Core.Commands;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.Archives;
using Xcmd.Infrastructure.Commands;

namespace Xcmd.Desktop.Features.CommandLine;

internal sealed class CommandLineController(CommandLineView view, IArchiveContents archiveContents, UiActions ui,
    Func<PanelView> activePanel, Action focusActivePanel, Func<PanelView, bool> canReturnFocus, Action stopNameSearch,
    Func<ExternalLaunch, Task> launch, Func<bool> holdEnter, Action escapeEditor)
{
    internal static readonly Shortcut FocusKey = new("Ctrl+L");
    internal static readonly ShortcutActions<CommandLineController> SharedKeys = CreateSharedKeys();
    internal static readonly ShortcutActions<CommandLineController> EditorKeys = CreateEditorKeys();
    internal static readonly ShortcutActions<CommandLineController> PanelKeys = CreatePanelKeys();
    internal static string EditorHelp => string.Join("\n", EditorKeys.Entries.Concat(SharedKeys.Entries).Select(e => $"{e.Keys}: {e.Description}"));
    private bool running;

    private static ShortcutActions<CommandLineController> CreateSharedKeys()
    {
        var keys = new ShortcutActions<CommandLineController>(ShortcutCategory.Command);
        keys.Bind("Alt+Up", "Recall the previous command", c => c.BrowseHistory(true));
        keys.Bind("Ctrl+Enter", "Insert the current file name", c => c.InsertCurrentArgument(false));
        keys.Bind("Ctrl+Shift+Enter", "Insert the full path", c => c.InsertCurrentArgument(true));
        return keys;
    }

    private static ShortcutActions<CommandLineController> CreateEditorKeys()
    {
        var keys = new ShortcutActions<CommandLineController>(ShortcutCategory.Command);
        keys.Bind("Ctrl+Space", "Complete a name or path. Choose a suggestion with ↑ or ↓ and accept it with Enter", c => c.Complete());
        keys.Bind("Escape", "Dismiss completions or clear the command", c => c.Escape());
        keys.Bind("Ctrl+C", "Copy the selected text, or the entire command when nothing is selected", c => c.CopyAll(), c => c.NoSelection);
        keys.Bind("Alt+Down", "Recall the next command", c => c.BrowseHistory(false));
        keys.Bind("Up / Down", "Return to the file panel and keep the command draft", c => c.ReturnToPanel());
        keys.Bind("Enter", "Run the command or change folders with cd", c => c.RunCommand());
        return keys;
    }

    private static ShortcutActions<CommandLineController> CreatePanelKeys()
    {
        var keys = new ShortcutActions<CommandLineController>(ShortcutCategory.Command);
        keys.Bind("Left / Right", "Focus the command line from the file list", c => c.FocusCommand(), c => c.FileListFocused);
        return keys;
    }

    private bool FileListFocused => activePanel().Table.IsKeyboardFocusWithin;
    private bool NoSelection => view.Editor.SelectionStart == view.Editor.SelectionEnd;
    private void FocusCommand() => view.FocusCommand();
    private void BrowseHistory(bool previous) => view.BrowseHistory(previous);
    private void CopyAll() => ui.Execute(view.CopyAllAsync);
    private void Complete() => ui.Execute(view.CompleteAsync);
    private void ReturnToPanel() => focusActivePanel();
    private void Escape() => escapeEditor();
    private void RunCommand()
    {
        if (holdEnter())
            ui.Execute(RunAsync);
    }

    public bool HandleEditorKey(KeyEventArgs e) => view.Completions.HandleKey(e) || SharedKeys.Route(this, e) || EditorKeys.Route(this, e);

    public bool HandlePanelShortcut(KeyEventArgs e)
    {
        if (!SharedKeys.Route(this, e) && !PanelKeys.Route(this, e))
            return false;
        stopNameSearch();
        return true;
    }

    private async Task RunAsync()
    {
        var original = view.Editor.Text;
        if (running || string.IsNullOrWhiteSpace(original))
            return;
        var panel = activePanel();
        var directory = ArchivePath.WorkingDirectory(panel.Session.DirectoryPath);
        running = true;
        try
        {
            var command = Xcmd.Core.Commands.CommandLine.Parse(original);
            ui.SetStatus(command.ChangesDirectory ? "Opening directory: " + command.Target : "Opening: " + original.Trim());
            var (text, status) = command.ChangesDirectory
                ? (original, await ChangeDirectoryAsync(panel, command.Target, directory))
                : await LaunchAsync(command, original, directory);
            view.AddHistory(text.Trim());
            if (view.Editor.Text == original)
                ClearAfterRun(panel);
            ui.SetError(null);
            ui.SetStatus(status);
        }
        finally { running = false; }
    }

    /// <summary>Runs the command and returns the command text as launched, which can differ after layout recovery.</summary>
    private async Task<(string Text, string Status)> LaunchAsync(CommandLineAction command, string text, string directory)
    {
        var launched = await CommandLayoutRecovery.LaunchAsync(LaunchPlans.RunCommand(command, directory), launch);
        if (launched.Target != command.Target)
            text = Xcmd.Core.Commands.CommandLine.FormatArgument(launched.Target) + (launched.Arguments.Length == 0 ? "" : " " + launched.Arguments);
        return (text, "Opened: " + text.Trim());
    }

    private void ClearAfterRun(PanelView panel)
    {
        view.Clear();
        if (view.HasKeyboardFocus && canReturnFocus(panel))
            panel.FocusCurrent(scrollIntoView: false);
    }

    private static async Task<string> ChangeDirectoryAsync(PanelView panel, string target, string workingDirectory)
    {
        var requested = Xcmd.Core.Commands.CommandLine.DirectoryPath(target, workingDirectory, PanelView.HomeDirectory);
        var previous = panel.Session.DirectoryPath;
        if (!await panel.LoadNearestExistingAsync(requested))
            throw new IOException(panel.Session.Error ?? "The directory could not be opened.");

        var opened = panel.Session.DirectoryPath;
        if (opened.Equals(requested, StringComparison.OrdinalIgnoreCase) || panel.TryRevealFile(requested))
            return "Directory: " + panel.DisplayPath;

        var missing = Path.GetRelativePath(opened, requested);
        var status = $"Path not found: {missing}. Current directory: {panel.DisplayPath}";
        if (opened.Equals(previous, StringComparison.OrdinalIgnoreCase))
            throw new DirectoryNotFoundException(status);
        return status;
    }

    private void InsertCurrentArgument(bool fullPath)
    {
        var panel = activePanel();
        if (panel.Current is not { } row)
            return;
        if (ArchivePath.IsEntry(row.Entry.FullPath))
        {
            if (row.Entry.IsDirectory)
            {
                ui.SetError("Extract this folder before opening it externally.");
                return;
            }
            ui.Execute(async () => view.InsertArgument(await archiveContents.MaterializeAsync(row.Entry.FullPath, CancellationToken.None)));
            return;
        }
        view.InsertArgument(fullPath || panel.IsSearchResults ? row.Entry.FullPath : row.Name);
    }
}

// @implements register-shortcuts, choose-view-mode, find-viewer-text, open-viewers, open-viewed-file, follow-log, read-large-files, read-working-file-diff, quick-view-file
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Viewer.Reading;
using Xcmd.Desktop.Features.Viewer.Structured;

namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer
{
    internal static readonly Shortcut QuickViewToggle = new("Ctrl+Q", matchPhysical: true);

    private void OpenExternally()
    {
        if (AllowExternalAction())
            RunExternal(() => open(CurrentPath));
    }
    private void EditFromKeyboard()
    {
        if (!AllowExternalAction() || editKeyHeld)
            return;
        editKeyHeld = true;
        RunExternal(() => edit(CurrentPath));
    }
    private void Page(int direction) => MoveViewport(direction * Math.Max(20, (textScroll?.Viewport.Height ?? 500) - 20));
    private void MoveBlock(int direction)
    {
        var delta = direction * FileSlice.PageSize;
        if (diff == null)
            Run(t => LoadPageAsync((structuredReader.IsActive ? FirstVisibleByte : ByteOffset) + delta, t));
        else
            PlaceDiff(DiffTop + delta);
    }

    internal static partial class ReaderShortcuts
    {
        internal enum ViewerScope
        {
            Early, Close, File, Search, Reading, External
        }
        internal sealed record ViewerCommand(Shortcut Key, string Title, string Id, string? Menu, ViewerScope Scope, Action<FileViewer> Run,
            string Topic = ShortcutCategory.Reader, string? Description = null, Func<FileViewer, bool>? When = null,
            Action<FileViewer, MenuItem>? Attach = null, bool TextOnly = false, Action<FileViewer>? OnKey = null);
        internal static readonly Shortcut EditKey = new("F4");

        internal static readonly ViewerCommand[] Shortcuts =
        [
            new(EditKey, "Edit in Notepad++", "edit", "File", ViewerScope.File, v => v.RunExternal(() => v.edit(v.CurrentPath)),
                When: v => v.HasFile, Attach: (v, i) => v.editItem = i, OnKey: v => v.EditFromKeyboard()),
            new(new("Ctrl+Enter"), "Open externally", "open", "File", ViewerScope.File, v => v.OpenExternally(),
                When: v => v.HasFile, Attach: (v, i) => v.openItem = i),
            new(StructuredJsonReader.CopyKey, "Copy selection", "copy", "File", ViewerScope.Reading, v => v.structuredReader.Copy(), When: v => v.TextContent.IsKeyboardFocusWithin, TextOnly: true),
            new(StructuredJsonReader.SelectAllKey, "Select all", "select-all", "File", ViewerScope.Reading, v => { v.TextContent.Focus(); v.structuredReader.SelectAll(); }, When: v => v.TextContent.IsKeyboardFocusWithin, TextOnly: true),
            new(new("Escape"), "Clear search", "clear-search", "Search", ViewerScope.Close, v => v.ClearSearch(), ShortcutCategory.FindText,
                When: v => v.IsSearchVisible, TextOnly: true),
            new(new("Escape / Ctrl+W"), "Close", "close", "File", ViewerScope.Close, v => v.close(), Description: "Close the viewer"),
            .. ModeCommands(),
            new(ReaderKeys.DiffKey, "Show Diff", "diff", "View", ViewerScope.External, v => v.ToggleDiff(), ShortcutCategory.Git,
                "In the viewer, switch between file text and its Git diff", Attach: (v, i) => v.diffItem = i),
            new(new("W / Ctrl+R"), "Word wrap", "wrap", "View", ViewerScope.Reading, v => v.ToggleWrapping(),
                Description: "Toggle word wrap", Attach: (v, i) => v.wrapItem = CheckItem(i)),
            new(new("Ctrl+I"), "File information", "information", "View", ViewerScope.Reading, v => v.ToggleInformation(),
                Attach: (v, i) => v.informationItem = CheckItem(i)),
            new(new("Ctrl+Shift+F"), "Follow end of file", "follow", "View", ViewerScope.Early, v => v.ToggleFollowing(),
                Attach: (v, i) => v.followItem = CheckItem(i)),
            .. SearchCommands(),
            new(new("PageUp"), "Page up", "previous-page", "Navigate", ViewerScope.Reading, v => v.Page(-1), Attach: (v, i) => v.previousPage = i),
            new(new("PageDown / Space"), "Page down", "next-page", "Navigate", ViewerScope.Reading, v => v.Page(1), Attach: (v, i) => v.nextPage = i),
            new(new("Ctrl+Home"), "Beginning of file", "first-page", "Navigate", ViewerScope.Reading, v => v.Run(t => v.SeekBoundaryAsync(false, t)), TextOnly: true),
            new(new("Ctrl+End"), "End of file", "last-page", "Navigate", ViewerScope.Reading, v => v.Run(t => v.SeekBoundaryAsync(true, t)), TextOnly: true),
            new(ReaderKeys.QuickViewFocus, "Return to file list", "focus-file-list", "Navigate", ViewerScope.External, v => v.FileListFocusRequested?.Invoke()),
            new(ReaderKeys.PreviousFileKey, "Previous file", "previous-file", "Navigate", ViewerScope.File, v => v.RunExternal(() => v.NavigateAsync(-1)),
                When: CanNavigateFiles, Attach: (v, i) => v.previousFile = i),
            new(ReaderKeys.NextFileKey, "Next file", "next-file", "Navigate", ViewerScope.File, v => v.RunExternal(() => v.NavigateAsync(1)),
                When: CanNavigateFiles, Attach: (v, i) => v.nextFile = i),
            new(ReaderKeys.PreviousChangeKey, "Previous Change", "previous-change", "Navigate", ViewerScope.External, v => v.MoveToChange(true), ShortcutCategory.Git, Attach: (v, i) => v.previousChange = i),
            new(ReaderKeys.NextChangeKey, "Next Change", "next-change", "Navigate", ViewerScope.External, v => v.MoveToChange(false), ShortcutCategory.Git, Attach: (v, i) => v.nextChange = i),
            new(new("Alt+PageUp"), "Read the previous block of file data", "previous-block", null, ViewerScope.Reading, v => v.MoveBlock(-1)),
            new(new("Alt+PageDown"), "Read the next block of file data", "next-block", null, ViewerScope.Reading, v => v.MoveBlock(1)),
        ];

        private static ViewerCommand[] SearchCommands() =>
        [
            new(new("Ctrl+F"), "Find", "find", "Search", ViewerScope.Search, v => v.FocusSearch(), ShortcutCategory.FindText, TextOnly: true),
            new(new("F3"), "Next match", "find-next", "Search", ViewerScope.Search, v => v.FindMatch(1), ShortcutCategory.FindText, TextOnly: true),
            new(new("Shift+F3"), "Previous match", "find-previous", "Search", ViewerScope.Search, v => v.FindMatch(-1), ShortcutCategory.FindText, TextOnly: true),
            new(new("Tab"), "Next match while searching", "tab-next", null, ViewerScope.Search, v => v.FindMatch(1), ShortcutCategory.FindText, When: v => !string.IsNullOrEmpty(v.Search.Text)),
            new(new("Shift+Tab"), "Previous match while searching", "tab-previous", null, ViewerScope.Search, v => v.FindMatch(-1), ShortcutCategory.FindText, When: v => !string.IsNullOrEmpty(v.Search.Text)),
            new(new("Enter"), "Find the next match from the search field", "enter-next", null, ViewerScope.Search, v => v.FindMatch(1), ShortcutCategory.FindText, When: v => v.Search.IsKeyboardFocusWithin),
            new(new("Shift+Enter"), "Find the previous match from the search field", "enter-previous", null, ViewerScope.Search, v => v.FindMatch(-1), ShortcutCategory.FindText, When: v => v.Search.IsKeyboardFocusWithin)
        ];

        internal static IEnumerable<ShortcutHelp> ShortcutHelp() =>
            Shortcuts.Select(c => new ShortcutHelp(c.Topic, c.Key.Keys, c.Description ?? c.Title))
                .Append(new(ShortcutCategory.FindText, "Alt+letter", "Find text in the file"));

        internal static bool Route(FileViewer reader, ViewerScope scope, KeyEventArgs e)
        {
            foreach (var command in Shortcuts)
            {
                if (command.Scope != scope || !command.Key.Matches(e) || command.When?.Invoke(reader) == false)
                    continue;
                (command.OnKey ?? command.Run)(reader);
                return true;
            }
            return false;
        }

        private static MenuItem CheckItem(MenuItem item)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            return item;
        }
        private static bool CanNavigateFiles(FileViewer v) => v.HasFile && !v.IsEmbedded && v.Mode != FileViewMode.Structured;
        private static IEnumerable<ViewerCommand> ModeCommands()
        {
            foreach (var mode in new[] { FileViewMode.Text, FileViewMode.Binary, FileViewMode.Hex })
                yield return new(new(((Key)((int)Key.D1 + (int)mode)).ToString()), mode.ToString(), "mode." + mode.ToString().ToLowerInvariant(), "View", ViewerScope.Reading,
                    v => v.Run(t => v.ChangeModeAsync(mode, t)), Description: "Switch to " + mode.ToString().ToLowerInvariant() + " view", Attach: (v, i) => v.modeItems[mode] = ModeItem(i));
            yield return new(new("D4"), "Specialized", "mode.specialized", "View", ViewerScope.Reading, v => v.Run(v.OpenSpecializedViewAsync),
                Description: "Open the specialized view for an image or JSON file", Attach: (v, i) => v.specializedModeItem = ModeItem(i));
        }

        private static MenuItem ModeItem(MenuItem item)
        {
            item.ToggleType = MenuItemToggleType.Radio;
            item.GroupName = "mode";
            return item;
        }
    }
}

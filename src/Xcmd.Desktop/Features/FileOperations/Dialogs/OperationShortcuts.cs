// @implements register-shortcuts, transfer-entries, delete-entries, resolve-conflicts, recover-operations, create-archive
namespace Xcmd.Desktop.Features.FileOperations.Dialogs;

internal static class OperationShortcuts
{
    internal static readonly ShortcutGroup Keys = new(ShortcutCategory.Dialogs);
    internal static readonly Shortcut Copy = Keys.Define("Alt+C", "Confirm a copy in its destination dialog");
    internal static readonly Shortcut Move = Keys.Define("Alt+M", "Confirm a move in its destination dialog");
    internal static readonly Shortcut Zip = Keys.Define("Alt+C", "Create a ZIP in the archive name dialog");
    internal static readonly Shortcut Recycle = Keys.Define("Alt+R", "Choose the Recycle Bin");
    internal static readonly Shortcut Permanent = Keys.Define("Alt+P", "Choose permanent deletion");
    internal static readonly Shortcut ConfirmDelete = Keys.Define("Alt+Y", "Confirm the selected deletion mode");
    internal static readonly Shortcut Replace = Keys.Define("Alt+R", "Replace the destination on a name conflict");
    internal static readonly Shortcut Skip = Keys.Define("Alt+S", "Skip the item on a name conflict");
    internal static readonly Shortcut Rename = Keys.Define("Alt+M", "Use a new name on a conflict");
    internal static readonly Shortcut Apply = Keys.Define("Alt+A", "Apply the conflict choice to all remaining items");
    internal static readonly Shortcut Retry = Keys.Define("Alt+R", "Retry after a file error");
    internal static readonly Shortcut SkipError = Keys.Define("Alt+S", "Skip after a file error");
    internal static readonly Shortcut SkipAll = Keys.Define("Alt+E", "Skip similar errors");
    internal static readonly Shortcut Cancel = Keys.Define("Alt+N / Escape", "Cancel the operation dialog");
}

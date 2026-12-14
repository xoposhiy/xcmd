// @implements discover-shortcuts, register-shortcuts
using Xcmd.Desktop.Features.CommandLine;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.FileOperations.Dialogs;
using Xcmd.Desktop.Features.Navigation;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Features.Search;
using Xcmd.Desktop.Features.Viewer;
using Xcmd.Desktop.Features.Viewer.Inspector;
using Xcmd.Desktop.Features.Viewer.Structured;
using Xcmd.Desktop.Workspace.Help;

namespace Xcmd.Desktop.Workspace;

internal static class ShortcutTopics
{
    public static ShortcutTopic[] Create(IEnumerable<ShortcutHelp> commands, bool connected)
    {
        IEnumerable<ShortcutHelp> entries =
        [
            .. commands, DirectoryNavigationDialog.NameSearchHelp,
            SessionActivityWindow.RefreshHelp, FeedbackSurface.UseControlHelp,
            .. PanelTable.MarkKeys.Entries,
            .. DirectoryNavigationDialog.Keys.Entries, .. DirectoryNavigationDialog.FavoriteKeys.Entries,
            .. CommandLineController.SharedKeys.Entries, .. CommandLineController.EditorKeys.Entries, .. CommandLineController.PanelKeys.Entries,
            .. FileSearchWindow.Keys.Entries, .. QueryHistoryPopup.Keys.Entries,
            .. FileViewer.ReaderShortcuts.ShortcutHelp(connected), .. StructuredJsonReader.Keys.Entries,
            .. OperationShortcuts.Keys.Entries,
            .. connected ? [] : CommentDialog.Keys.Entries
        ];
        return entries.GroupBy(e => e.Topic).OrderBy(topic => ShortcutCategory.Position(topic.Key)).Select(topic => new ShortcutTopic(topic.Key,
            topic.GroupBy(e => e.Description).Select(row =>
                (string.Join(" / ", row.Select(e => e.Keys).Distinct()), row.Key)).ToArray())).ToArray();
    }
}

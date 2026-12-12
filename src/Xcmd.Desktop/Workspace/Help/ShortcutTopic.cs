// @implements discover-shortcuts
namespace Xcmd.Desktop.Workspace.Help;

internal sealed record ShortcutTopic(string Title, (string Keys, string Action)[] Entries);

// @implements run-command, browse-history, search-result-panel, browse-archives, mark-entries
namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private void EscapeCommandLine()
    {
        if (ActivePanel.HasHistory && string.IsNullOrEmpty(CommandLine.Editor.Text))
        {
            Activate(ActivePanel);
            Execute(ActivePanel.ExitHistoryAsync);
        }
        else if (ActivePanel.IsSearchResults && string.IsNullOrEmpty(CommandLine.Editor.Text))
        {
            Activate(ActivePanel);
            Execute(ActivePanel.ExitSearchResultsAsync);
        }
        else if (!CancelOpeningArchives())
        {
            CommandLine.Clear();
            SetError(null);
            Activate(ActivePanel);
            ActivePanel.ClearMarks();
        }
    }
}

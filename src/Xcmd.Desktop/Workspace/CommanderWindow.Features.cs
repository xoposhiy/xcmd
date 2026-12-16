// @implements open-search-match, search-result-panel
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Search;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private void ShowFileSearch()
    {
        if (HasOpenDialog)
            return;
        var panel = ActivePanel;
        FileSearch.Show(panel.Session.DirectoryPath, dialog => ConfigureSearchDialog(panel, dialog), () => CloseSearch(panel));
    }

    private void ConfigureSearchDialog(PanelView panel, FileSearchWindow dialog)
    {
        dialog.GoRequested += result => Execute(async () =>
        {
            var entry = result.Entry;
            var directory = entry.IsDirectory ? entry.FullPath : ArchivePath.Parent(entry.FullPath)!;
            if (await panel.LoadAsync(directory, selectName: entry.IsDirectory ? null : entry.Name))
                ReturnToSearchPanel(panel, dialog);
            else
                SetError(panel.Session.Error);
        });
        dialog.ViewRequested += viewing.ViewSearchResults;
        dialog.PanelRequested += (root, results, selected) =>
        {
            panel.ShowSearchResults(root, results, selected);
            ReturnToSearchPanel(panel, dialog);
        };
    }

    private void ReturnToSearchPanel(PanelView panel, FileSearchWindow dialog)
    {
        dialog.Close();
        Activate();
        Activate(panel);
        panel.FocusCurrent();
    }

    private void CloseSearch(PanelView panel)
    {
        RecordActivity();
        if (IsActive)
            panel.FocusCurrent();
    }
}

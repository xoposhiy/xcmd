// @implements quick-view-file, open-viewers, recent-locations, compare-panel-files
namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private void ToggleQuickView()
    {
        keyboardHelp.HideHelp();
        if (!viewing.IsQuickViewOpen)
            RememberFileDirectory();
        viewing.ToggleQuickView(ActivePanel, OppositePanel);
    }

    private Task EditCurrentAsync()
    {
        RememberFileDirectory();
        return viewing.EditCurrentAsync(ActivePanel);
    }

    private void RememberFileDirectory()
    {
        if (ActivePanel.Current is { Entry.IsDirectory: false })
            RememberDirectory(ActivePanel);
    }

    private Task CompareCurrentFilesAsync() => viewing.CompareCurrentFilesAsync(Left.Current?.Entry, Right.Current?.Entry);
}

// @implements quick-view-file, browse-archives
using Avalonia.Input;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private bool HandleQuickViewKey(KeyEventArgs e)
    {
        if (Route(KeyScope.QuickView, e))
            return true;
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || nameSearch.Active || directorySizes.IsRunning || !viewing.IsQuickViewOpen)
            return false;
        return CancelOpeningArchives() || viewing.CloseQuickView();
    }

    private bool RouteQuickViewInput(KeyEventArgs e)
    {
        if (Route(KeyScope.QuickViewFocus, e))
        {
            e.Handled = true;
            return true;
        }
        if (!viewing.IsQuickViewFocused)
            return false;
        e.Handled = Route(KeyScope.QuickView, e);
        return true;
    }
}

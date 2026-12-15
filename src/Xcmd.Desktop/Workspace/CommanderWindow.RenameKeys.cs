// @implements rename-entry, navigate-panels
using Avalonia.Input;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private static readonly ShortcutGroup RenameKeys = new(ShortcutCategory.Dialogs);
    private static readonly Shortcut FinishRename = RenameKeys.Define("Enter", "Finish an inline rename");
    private static readonly Shortcut SwitchAfterRename = RenameKeys.Define("Tab", "Finish an inline rename and switch panels");

    private void HandleRenameKey(KeyEventArgs e)
    {
        if (ActivePanel.IsCommitting)
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            ActivePanel.CancelRename();
            ActivePanel.FocusCurrent();
            SetError(null);
            e.Handled = true;
        }
        else if (FinishRename.Matches(e) || SwitchAfterRename.Matches(e))
        {
            e.Handled = true;
            var panel = ActivePanel;
            var switchPanel = SwitchAfterRename.Matches(e);
            Execute(() => CommitRenameAsync(panel, switchPanel));
        }
    }

    private async Task CommitRenameAsync(PanelView panel, bool switchPanel)
    {
        var failure = await panel.CommitRenameAsync();
        SetError(null);
        if (failure != null)
            decisions.ShowRenameError(failure, panel, CompleteRename);
        else
            CompleteRename();

        void CompleteRename()
        {
            if (ActivePanel != panel)
                return;
            if (switchPanel)
                Activate(OppositePanel);
            ActivePanel.FocusCurrent();
        }
    }
}

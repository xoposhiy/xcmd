// @implements navigate-panels, run-command, browse-history, open-viewers, see-repository-state
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private PanelView GetActivePanel() => ActivePanel;

    private void FocusAfterCommandEditor()
    {
        Activate(ActivePanel);
        ActivePanel.FocusCurrent();
    }

    private void CancelPanelLoads()
    {
        Left.Session.CancelLoad();
        Right.Session.CancelLoad();
    }

    private void OnViewerClosed()
    {
        RecordActivity();
        if (IsActive)
            ActivePanel.FocusCurrent();
    }

    private void RestoreFocusAfterGitAction()
    {
        RecordActivity();
        ActivePanel.FocusCurrent(scrollIntoView: false);
    }
}

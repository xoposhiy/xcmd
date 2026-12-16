// @implements report-control
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xcmd.Desktop.Features.Viewer;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private void RestoreFeedbackFocus(Control? previousFocus)
    {
        if (previousFocus != null && (previousFocus == CommandLine.Editor || panelSources.IsFilterControl(previousFocus) ||
            previousFocus.FindAncestorOfType<FileViewer>(includeSelf: true) != null) && previousFocus.Focus())
            return;
        ActivePanel.FocusCurrent();
    }
}

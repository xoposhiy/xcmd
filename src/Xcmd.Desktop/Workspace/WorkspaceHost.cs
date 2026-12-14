// @implements navigate-panels, shared-controls
using Avalonia.Controls;
using Xcmd.Desktop.Features.Feedback;

namespace Xcmd.Desktop.Workspace;

internal sealed record WorkspaceHost(Window Owner, WorkspacePanels Panels, UiActions Ui,
    FeedbackController Feedback, Func<bool> HasOpenDialog, Action RecordActivity, PanelNameSearch NameSearch);

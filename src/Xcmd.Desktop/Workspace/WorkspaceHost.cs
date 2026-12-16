// @implements navigate-panels, shared-controls
using Avalonia.Controls;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Shared.Ui;
using Xcmd.Desktop.Workspace.Sources;

namespace Xcmd.Desktop.Workspace;

internal sealed record WorkspaceHost(Window Owner, FeedbackController Feedback, IPanelSourcePanels Panels, UiActions Ui,
    Func<bool> HasOpenDialog, Action RecordActivity, IPanelNameSearch NameSearch) : IPanelSourceHost;

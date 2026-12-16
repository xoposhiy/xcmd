// @implements agent-session-overview, view-recent-agent-sessions, open-other-panel
using Avalonia.Controls;
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Viewer.Inspector;
using Xcmd.Desktop.Features.Viewer.Inspector.Files;
using Xcmd.Desktop.Shared.Platform;

namespace Xcmd.Desktop.Workspace.Sources;

internal sealed partial class PanelSourceController
{
    private readonly List<SessionActivityWindow> inspectors = [];

    internal IReadOnlyList<Window> Inspectors => inspectors;
    internal InspectorHandoff[] CaptureInspectors() => inspectors.Select(viewer => viewer.Capture()).ToArray();
    internal void Inspect(PanelView panel)
    {
        if (panel.SelectedSession is not { } session)
        {
            host.Ui.SetError("Select a session to inspect.");
            return;
        }
        OpenInspector(session);
    }

    internal void OpenInspector(AgentSession session, InspectorHandoff? saved = null)
    {
        var viewer = new SessionActivityWindow(new SessionActivityWindowOptions
        {
            Session = session,
            Source = agentSessions,
            Feedback = host.Feedback,
            UseFile = UseSessionFile,
            FileTypes = host.Panels.Left.FileTypes
        })
            .WithFeedbackId("PanelSource.activityInspector");
        TrackInspector(viewer);
        viewer.OpenFor(host.Owner, saved);
    }

    internal void SetFileTypes(FileTypes types)
    {
        foreach (var inspector in inspectors)
            inspector.SetFileTypes(types);
    }

    private void UseSessionFile(string path, SessionFileCommand command)
    {
        if (command == SessionFileCommand.Open)
        {
            actions.ViewLocalFile(path);
            return;
        }
        host.Ui.Execute(async () =>
        {
            var panel = command == SessionFileCommand.LocateLeft ? host.Panels.Left : host.Panels.Right;
            var loaded = await panel.LoadAsync(Path.GetDirectoryName(path)!, selectName: Path.GetFileName(path));
            host.Owner.Activate();
            if (!loaded)
            {
                host.Ui.SetError(panel.Session.Error);
                return;
            }
            panel.LeaveSpecialSource();
            host.Panels.Activate(panel);
            panel.FocusCurrent();
        });
    }

    private void TrackInspector(SessionActivityWindow viewer)
    {
        inspectors.Add(viewer);
        viewer.Opened += (_, _) => TaskbarIdentity.Configure(viewer, host.Ui.Trace);
        host.Feedback.Attach(viewer);
        viewer.Closed += (_, _) =>
        {
            inspectors.Remove(viewer);
            host.RecordActivity();
            if (host.Owner.IsActive)
                host.Panels.Active.FocusCurrent();
        };
    }
}

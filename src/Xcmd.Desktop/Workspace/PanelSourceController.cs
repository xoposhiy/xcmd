// @implements navigate-panels, view-recent-agent-sessions, resume-agent-session, agent-session-overview, recent-locations, favorite-locations, browse-agentic-skills
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Core.Commands;
using Xcmd.Core.Reader;
using Xcmd.Core.Sessions;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Features.Viewer.Inspector;
using Xcmd.Desktop.Features.Viewer.Inspector.Files;
using Xcmd.Desktop.Shared.Platform;
using Xcmd.Infrastructure.AgentSkills;
using Xcmd.Infrastructure.SessionCatalog;

namespace Xcmd.Desktop.Workspace;

internal sealed record PanelSourceActions(Action<PanelView> Prepare, Func<Key, bool> BeginLaunchKey,
    Func<KeyEventArgs, bool> RouteLocationKey, Action ViewCurrent, Action<string> ViewLocalFile,
    Func<ExternalLaunch, Task> LaunchExternalAsync, Action HideKeyboardHelp);

internal sealed partial class PanelSourceController
{
    private readonly WorkspaceHost host;
    private readonly PanelSourceActions actions;
    private readonly IAgentSessions agentSessions;
    private readonly IAgentSkills agentSkills;
    private ContextMenu? sourceMenu;
    private readonly List<SessionActivityWindow> inspectors = [];

    internal PanelSourceController(WorkspaceHost host, PanelSourceActions actions,
        IAgentSessions? source, IAgentSkills? skills)
    {
        this.host = host;
        this.actions = actions;
        if (source == null)
        {
            var readers = new AgentSessions();
            host.Owner.Closed += async (_, _) => await readers.DisposeAsync();
            source = readers;
        }
        agentSessions = source;
        agentSkills = skills ?? new AgentSkills();
        host.Owner.Closed += (_, _) =>
        {
            foreach (var viewer in inspectors.ToArray())
                viewer.Close();
        };
        host.Owner.Activated += (_, _) => SetWindowActive(true);
        host.Owner.Deactivated += (_, _) => SetWindowActive(false);
    }

    private void SetWindowActive(bool active)
    {
        host.Panels.Left.WindowActivationChanged(active);
        host.Panels.Right.WindowActivationChanged(active);
    }

    internal bool IsOpen => sourceMenu?.IsOpen == true;
    internal IReadOnlyList<Window> Inspectors => inspectors;
    internal InspectorHandoff[] CaptureInspectors() => inspectors.Select(viewer => viewer.Capture()).ToArray();

    internal void ChoosePanelSource(PanelView panel)
    {
        actions.Prepare(panel);
        panel.FocusCurrent();
        var menu = new ContextMenu { Placement = PlacementMode.BottomEdgeAlignedLeft }.WithFeedbackId("PanelSource.menu");
        MenuItem? current = null;
        var root = Path.GetPathRoot(panel.Session.DirectoryPath);
        IEnumerable<string> drives = AgentSessions.Drives();
        if (!string.IsNullOrEmpty(root))
            drives = drives.Where(drive => !drive.Equals(root, StringComparison.OrdinalIgnoreCase)).Append(root);
        foreach (var drive in drives)
            AddItem(drive, !panel.ShowsSpecialSource && drive == root, () => host.Ui.Execute(async () =>
            {
                if (!await panel.LoadAsync(panel.Session.DirectoryForDrive(drive), nearestExistingParent: true))
                {
                    host.Ui.SetError(panel.Session.Error);
                    return;
                }
                panel.LeaveSpecialSource();
                host.Panels.Activate(panel);
                panel.FocusCurrent();
            }));
        menu.Items.Add(new Separator().WithFeedbackId("PanelSource.separator"));
        AddSessions("_All Agent Sessions", null);
        foreach (var agent in new[] { SessionAgent.ClaudeCode, SessionAgent.Codex })
        {
            var item = AddSessions(agent == SessionAgent.ClaudeCode ? "_Claude Code" : "Code_x", agent);
            item.Padding += new Thickness(16, 0, 0, 0);
        }
        menu.Items.Add(new Separator().WithFeedbackId("PanelSource.skillsSeparator"));
        AddItem("A_gentic Skills", panel.ShowsAgentSkills, () => ShowSkills(panel));
        sourceMenu = menu;
        menu.Closed += (_, _) => { if (sourceMenu == menu) sourceMenu = null; };
        menu.Open(panel.SourceMenuAnchor);
        current?.Focus(NavigationMethod.Directional);

        MenuItem AddSessions(string title, SessionAgent? filter) =>
            AddItem(title, panel.ShowsAgentSessions && panel.AgentFilter == filter, () => ShowSessions(panel, filter));

        MenuItem AddItem(string title, bool isCurrent, Action action)
        {
            var item = new MenuItem { Header = title }.WithFeedbackId("PanelSource.item");
            // Opening the menu under a stationary pointer also raises PointerEnteredItem.
            item.PointerEnteredItem += (_, e) => e.Handled = true;
            item.PointerMoved += (_, _) => { if (!item.IsSelected) item.Focus(NavigationMethod.Pointer); };
            item.Click += (_, _) => { menu.Close(); action(); };
            menu.Items.Add(item);
            if (isCurrent)
                current = item;
            return item;
        }
    }

    internal void ShowSessions(PanelView panel, SessionAgent? filter)
    {
        host.Ui.Execute(() => panel.ShowAgentSessionsAsync(agentSessions, filter));
        host.Panels.Activate(panel);
        panel.FocusCurrent();
    }

    internal bool RouteKey(KeyEventArgs e)
    {
        var panel = host.Panels.Active;
        if (!panel.ShowsSpecialSource || !panel.IsKeyboardFocusWithin || PanelShortcuts.SwitchKey.IsKey(e))
            return false;
        if (panel.ShowsAgentSkills)
            return RouteSkillsKey(panel, e);
        if (PanelShortcuts.LocateLeft.Matches(e) || PanelShortcuts.LocateRight.Matches(e))
        {
            var target = PanelShortcuts.LocateLeft.Matches(e) ? host.Panels.Left : host.Panels.Right;
            if (target != panel && panel.SelectedSession is { } session)
                host.Ui.Execute(() => OpenProjectAsync(target, session));
            e.Handled = true;
            return true;
        }
        if (PanelShortcuts.ViewKey.Matches(e))
        {
            Inspect(panel);
            e.Handled = true;
        }
        else if (PanelShortcuts.OpenKey.Matches(e))
        {
            if (actions.BeginLaunchKey(e.Key))
                host.Ui.Execute(() => ResumeAsync(panel));
            e.Handled = true;
        }
        else
            e.Handled = actions.RouteLocationKey(e) ||
            (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) || panel.HandleCursorKey(e);
        return true;
    }

    private async Task OpenProjectAsync(PanelView target, AgentSession session)
    {
        if (!Path.IsPathFullyQualified(session.ProjectDirectory))
        {
            host.Ui.SetError("The session has no local project folder.");
            return;
        }
        if (await target.LoadAsync(session.ProjectDirectory))
            target.LeaveSpecialSource();
        else
            host.Ui.SetError(target.Session.Error);
    }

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
        var viewer = new SessionActivityWindow(session, agentSessions, host.Feedback, UseSessionFile, host.Panels.Left.FileTypes)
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

    internal Task ResumeAsync(PanelView panel) => panel.SelectedSession is { } session
        ? actions.LaunchExternalAsync(agentSessions.Resume(session)) : Task.CompletedTask;
}

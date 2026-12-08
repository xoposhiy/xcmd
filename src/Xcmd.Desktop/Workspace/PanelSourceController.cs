// @implements navigate-panels, view-recent-agent-sessions, resume-agent-session, inspect-agent-session, recent-locations, favorite-locations, browse-agentic-skills
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Xcmd.Core;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Viewer;
using Xcmd.Desktop.Shared.Platform;
using Xcmd.Infrastructure;

namespace Xcmd.Desktop.Workspace;

internal sealed partial class PanelSourceController
{
    private readonly CommanderWindow window;
    private readonly IAgentSessions agentSessions;
    private readonly IAgentSkills agentSkills;
    private ContextMenu? sourceMenu;
    private readonly List<Window> inspectors = [];

    internal PanelSourceController(CommanderWindow window, IAgentSessions? source, IAgentSkills? skills)
    {
        this.window = window;
        if (source == null)
        {
            var readers = new AgentSessions();
            window.Closed += async (_, _) => await readers.DisposeAsync();
            source = readers;
        }
        agentSessions = source;
        agentSkills = skills ?? new AgentSkills();
        window.Closed += (_, _) =>
        {
            foreach (var viewer in inspectors.ToArray()) viewer.Close();
        };
        window.Activated += (_, _) => SetWindowActive(true);
        window.Deactivated += (_, _) => SetWindowActive(false);
    }

    private void SetWindowActive(bool active)
    {
        window.Left.WindowActivationChanged(active);
        window.Right.WindowActivationChanged(active);
    }

    internal bool IsOpen => sourceMenu?.IsOpen == true;
    internal IReadOnlyList<Window> Inspectors => inspectors;
    internal InspectorHandoff[] CaptureInspectors() => inspectors.Select(v => v is SessionActivityWindow activity
        ? activity.Capture() : ((LegacySessionInspectorWindow)v).Capture()).ToArray();

    internal void ChoosePanelSource(PanelView panel)
    {
        window.PreparePanelSource(panel);
        panel.FocusCurrent();
        var menu = new ContextMenu { Placement = PlacementMode.BottomEdgeAlignedLeft }.WithFeedbackId("PanelSource.menu");
        MenuItem? current = null;
        var root = Path.GetPathRoot(panel.Session.DirectoryPath);
        IEnumerable<string> drives = AgentSessions.Drives();
        if (!string.IsNullOrEmpty(root))
            drives = drives.Where(drive => !drive.Equals(root, StringComparison.OrdinalIgnoreCase)).Append(root);
        foreach (var drive in drives)
            AddItem(drive, !panel.ShowsSpecialSource && drive == root, () => window.Execute(async () =>
            {
                if (!await panel.LoadAsync(panel.Session.DirectoryForDrive(drive), nearestExistingParent: true))
                { window.SetError(panel.Session.Error); return; }
                panel.LeaveSpecialSource();
                window.Activate(panel);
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
            if (isCurrent) current = item;
            return item;
        }
    }

    internal void ShowSessions(PanelView panel, SessionAgent? filter)
    {
        window.Execute(() => panel.ShowAgentSessionsAsync(agentSessions, filter));
        window.Activate(panel);
        panel.FocusCurrent();
    }

    internal bool RouteKey(KeyEventArgs e)
    {
        var panel = window.ActivePanel;
        if (!panel.ShowsSpecialSource || !panel.IsKeyboardFocusWithin || CommanderWindow.SwitchKey.IsKey(e)) return false;
        if (panel.ShowsAgentSkills) return RouteSkillsKey(panel, e);
        if (PanelShortcuts.LocateLeft.Matches(e) || PanelShortcuts.LocateRight.Matches(e))
        {
            var target = PanelShortcuts.LocateLeft.Matches(e) ? window.Left : window.Right;
            if (target != panel && panel.SelectedSession is { } session) window.Execute(() => OpenProjectAsync(target, session));
            e.Handled = true;
            return true;
        }
        if (PanelShortcuts.ViewKey.Matches(e))
        {
            Inspect(panel);
            e.Handled = true;
        }
        else if (PanelShortcuts.LegacyInspectorKey.Matches(e))
        {
            Inspect(panel, legacy: true);
            e.Handled = true;
        }
        else if (CommanderWindow.OpenKey.Matches(e))
        {
            if (window.BeginLaunchKey(e.Key)) window.Execute(() => ResumeAsync(panel));
            e.Handled = true;
        }
        else e.Handled = RouteLocationKey(e) ||
            (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) || panel.HandleCursorKey(e);
        return true;
    }

    private async Task OpenProjectAsync(PanelView target, AgentSession session)
    {
        if (!Path.IsPathFullyQualified(session.ProjectDirectory)) { window.SetError("The session has no local project folder."); return; }
        if (await target.LoadAsync(session.ProjectDirectory)) target.LeaveSpecialSource();
        else window.SetError(target.Session.Error);
    }

    private bool RouteLocationKey(KeyEventArgs e) => window.HandleFavoritesShortcut(e) ||
        window.HandleWorkspaceShortcut(KeyScope.History, e) || window.HandleWorkspaceShortcut(KeyScope.Directory, e);

    internal void Inspect(PanelView panel, bool legacy = false)
    {
        if (panel.SelectedSession is not { } session) { window.SetError("Select a session to inspect."); return; }
        if (legacy) OpenLegacyInspector(session);
        else OpenInspector(session);
    }

    internal void OpenInspector(AgentSession session, InspectorHandoff? saved = null)
    {
        if (saved is { ActivityView: false }) { OpenLegacyInspector(session, saved); return; }
        var viewer = new SessionActivityWindow(session, agentSessions, window.Feedback, () => OpenLegacyInspector(session), UseSessionFile)
            .WithFeedbackId("PanelSource.activityInspector");
        TrackInspector(viewer);
        viewer.OpenFor(window, saved);
    }

    private void UseSessionFile(string path, SessionFileCommand command)
    {
        if (command == SessionFileCommand.Open)
        {
            window.ViewLocalFile(path);
            return;
        }
        window.Execute(async () =>
        {
            var panel = command == SessionFileCommand.LocateLeft ? window.Left : window.Right;
            var loaded = await panel.LoadAsync(Path.GetDirectoryName(path)!, selectName: Path.GetFileName(path));
            window.Activate();
            if (!loaded) { window.SetError(panel.Session.Error); return; }
            panel.LeaveSpecialSource();
            window.Activate(panel);
            panel.FocusCurrent();
        });
    }

    private void OpenLegacyInspector(AgentSession session, InspectorHandoff? saved = null)
    {
        var viewer = new LegacySessionInspectorWindow(session, agentSessions, window.Feedback).WithFeedbackId("PanelSource.inspector");
        TrackInspector(viewer);
        viewer.OpenFor(window, saved);
    }

    private void TrackInspector(Window viewer)
    {
        inspectors.Add(viewer);
        viewer.Opened += (_, _) => TaskbarIdentity.Configure(viewer, window.Trace.Add);
        window.Feedback.Attach(viewer);
        viewer.Closed += (_, _) =>
        {
            inspectors.Remove(viewer);
            window.RecordActivity();
            if (window.IsActive) window.ActivePanel.FocusCurrent();
        };
    }

    internal Task ResumeAsync(PanelView panel) => panel.SelectedSession is { } session
        ? window.LaunchExternalAsync(agentSessions.Resume(session)) : Task.CompletedTask;
}

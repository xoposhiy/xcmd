// @implements navigate-panels, view-recent-agent-sessions, resume-agent-session
using Avalonia.Input;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;

namespace Xcmd.Desktop.Workspace.Sources;

internal sealed partial class PanelSourceController
{
    internal bool RouteKey(KeyEventArgs e)
    {
        var panel = host.Panels.Active;
        if (!panel.ShowsSpecialSource || !panel.IsKeyboardFocusWithin || PanelShortcuts.SwitchKey.IsKey(e))
            return false;
        if (panel.ShowsAgentSkills)
            return RouteSkillsKey(panel, e);
        if (RouteSessionLocationKey(panel, e))
            return true;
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

    private bool RouteSessionLocationKey(PanelView panel, KeyEventArgs e)
    {
        var left = PanelShortcuts.LocateLeft.Matches(e);
        var right = PanelShortcuts.LocateRight.Matches(e);
        if (!left && !right)
            return false;
        var target = left ? host.Panels.Left : host.Panels.Right;
        if (target != panel && panel.SelectedSession is { } session)
            host.Ui.Execute(() => OpenProjectAsync(target, session));
        e.Handled = true;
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

    internal Task ResumeAsync(PanelView panel) => panel.SelectedSession is { } session
        ? actions.LaunchExternalAsync(agentSessions.Resume(session)) : Task.CompletedTask;
}

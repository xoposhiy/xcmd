// @implements navigate-panels, view-recent-agent-sessions, browse-agentic-skills
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Core.Commands;
using Xcmd.Core.Sessions;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Shared.Platform;
using Xcmd.Desktop.Shared.Ui;
using Xcmd.Infrastructure.AgentSkills;
using Xcmd.Infrastructure.SessionCatalog;

namespace Xcmd.Desktop.Workspace.Sources;

internal sealed record PanelSourceActions(Action<PanelView> Prepare, Func<Key, bool> BeginLaunchKey,
    Func<KeyEventArgs, bool> RouteLocationKey, Action ViewCurrent, Action<string> ViewLocalFile,
    Func<ExternalLaunch, Task> LaunchExternalAsync, Action HideKeyboardHelp);

internal interface IPanelSourceHost
{
    Window Owner
    {
        get;
    }
    FeedbackController Feedback
    {
        get;
    }
    IPanelSourcePanels Panels
    {
        get;
    }
    UiActions Ui
    {
        get;
    }
    Func<bool> HasOpenDialog
    {
        get;
    }
    Action RecordActivity
    {
        get;
    }
    IPanelNameSearch NameSearch
    {
        get;
    }
}

internal interface IPanelSourcePanels
{
    PanelView Left
    {
        get;
    }
    PanelView Right
    {
        get;
    }
    PanelView Active
    {
        get;
    }
    PanelView Other(PanelView panel);
    void Activate(PanelView panel);
}

internal interface IPanelNameSearch
{
    bool Active
    {
        get;
    }
    bool HandleKey(KeyEventArgs e);
    void Reset();
}

internal sealed partial class PanelSourceController
{
    private readonly IPanelSourceHost host;
    private readonly PanelSourceActions actions;
    private readonly IAgentSessions agentSessions;
    private readonly IAgentSkills agentSkills;
    private ContextMenu? sourceMenu;

    internal PanelSourceController(IPanelSourceHost host, PanelSourceActions actions,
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

    internal void ChoosePanelSource(PanelView panel)
    {
        actions.Prepare(panel);
        panel.FocusCurrent();
        var builder = new PanelSourceMenuBuilder(new PanelSourceMenuOptions
        {
            Panel = panel,
            Execute = action => host.Ui.Execute(action),
            SetError = host.Ui.SetError,
            Activate = host.Panels.Activate,
            ShowSessions = ShowSessions,
            ShowSkills = ShowSkills
        });
        builder.AddDrives();
        builder.AddSessions();
        builder.AddSkills();
        sourceMenu = builder.Menu;
        builder.Menu.Closed += (_, _) => { if (sourceMenu == builder.Menu) sourceMenu = null; };
        builder.Menu.Open(panel.SourceMenuAnchor);
        builder.Current?.Focus(NavigationMethod.Directional);
    }

    internal void ShowSessions(PanelView panel, SessionAgent? filter)
    {
        host.Ui.Execute(() => panel.ShowAgentSessionsAsync(agentSessions, filter));
        host.Panels.Activate(panel);
        panel.FocusCurrent();
    }


}

// @implements navigate-panels, view-recent-agent-sessions, browse-agentic-skills
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.SessionCatalog;

namespace Xcmd.Desktop.Workspace.Sources;

internal sealed class PanelSourceMenuOptions
{
    internal required PanelView Panel
    {
        get; init;
    }
    internal required Action<Func<Task>> Execute
    {
        get; init;
    }
    internal required Action<string?> SetError
    {
        get; init;
    }
    internal required Action<PanelView> Activate
    {
        get; init;
    }
    internal required Action<PanelView, SessionAgent?> ShowSessions
    {
        get; init;
    }
    internal required Action<PanelView> ShowSkills
    {
        get; init;
    }
}

internal sealed class PanelSourceMenuBuilder(PanelSourceMenuOptions options)
{
    private PanelView Panel => options.Panel;

    internal ContextMenu Menu { get; } = new ContextMenu { Placement = PlacementMode.BottomEdgeAlignedLeft }.WithFeedbackId("PanelSource.menu");
    internal MenuItem? Current
    {
        get; private set;
    }

    internal void AddDrives()
    {
        var root = Path.GetPathRoot(Panel.Session.DirectoryPath);
        IEnumerable<string> drives = AgentSessions.Drives();
        if (!string.IsNullOrEmpty(root))
            drives = drives.Where(drive => !drive.Equals(root, StringComparison.OrdinalIgnoreCase)).Append(root);
        foreach (var drive in drives)
            AddItem(drive, !Panel.ShowsSpecialSource && drive == root, () => options.Execute(async () =>
            {
                if (!await Panel.LoadNearestExistingAsync(Panel.Session.DirectoryForDrive(drive)))
                {
                    options.SetError(Panel.Session.Error);
                    return;
                }
                Panel.LeaveSpecialSource();
                options.Activate(Panel);
                Panel.FocusCurrent();
            }));
        Menu.Items.Add(new Separator().WithFeedbackId("PanelSource.separator"));
    }

    internal void AddSessions()
    {
        AddSession("_All Agent Sessions", null);
        foreach (var agent in new[] { SessionAgent.ClaudeCode, SessionAgent.Codex })
        {
            var item = AddSession(agent == SessionAgent.ClaudeCode ? "_Claude Code" : "Code_x", agent);
            item.Padding += new Thickness(16, 0, 0, 0);
        }
        Menu.Items.Add(new Separator().WithFeedbackId("PanelSource.skillsSeparator"));
    }

    internal void AddSkills() => AddItem("A_gentic Skills", Panel.ShowsAgentSkills, () => options.ShowSkills(Panel));

    private MenuItem AddSession(string title, SessionAgent? filter) =>
        AddItem(title, Panel.ShowsAgentSessions && Panel.AgentFilter == filter, () => options.ShowSessions(Panel, filter));

    private MenuItem AddItem(string title, bool isCurrent, Action action)
    {
        var item = new MenuItem { Header = title }.WithFeedbackId("PanelSource.item");
        // Opening the menu under a stationary pointer also raises PointerEnteredItem.
        item.PointerEnteredItem += (_, e) => e.Handled = true;
        item.PointerMoved += (_, _) => { if (!item.IsSelected) item.Focus(NavigationMethod.Pointer); };
        item.Click += (_, _) => { Menu.Close(); action(); };
        Menu.Items.Add(item);
        if (isCurrent)
            Current = item;
        return item;
    }
}

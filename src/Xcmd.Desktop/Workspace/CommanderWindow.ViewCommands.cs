// @implements open-viewers, browse-history, agent-session-overview, browse-agentic-skills
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    internal void ViewCurrent()
    {
        if (ActivePanel.ShowsAgentSessions)
            panelSources.Inspect(ActivePanel);
        else if (ActivePanel.ShowsAgentSkills)
            ViewSkill(ActivePanel);
        else if (ActivePanel.HasHistory)
            GitHistory.ViewCurrent();
        else if (!HasOpenDialog)
        {
            RememberFileDirectory();
            viewing.ViewCurrent(ActivePanel);
        }
    }

    private void ViewSkill(PanelView panel)
    {
        if (HasOpenDialog)
            return;
        if (panel.SelectedSkillPath is { } path)
            ViewLocalFile(path);
        else
            SetError("Select a skill to view.");
    }

    internal void ViewLocalFile(string path) => viewing.ViewFile(path);
}

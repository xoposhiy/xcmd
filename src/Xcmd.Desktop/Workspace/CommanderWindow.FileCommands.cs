// @implements open-viewers, browse-history, agent-session-overview, browse-agentic-skills, browse-archives, open-external-tool
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private async Task OpenCurrentAsync(PanelView panel)
    {
        if (panel.ShowsAgentSessions)
        {
            await panelSources.ResumeAsync(panel);
            return;
        }
        if (panel.ShowsAgentSkills)
        {
            ViewSkill(panel);
            return;
        }
        if (panel.HasHistory)
        {
            await GitHistory.OpenCurrentAsync(panel);
            return;
        }
        await OpenCurrentEntryAsync(panel);
    }

    private async Task OpenCurrentEntryAsync(PanelView panel)
    {
        if (panel.Current is not { } row)
            return;
        var entry = row.Entry;
        if (entry.IsParent)
        {
            await OpenParentAsync(panel);
            return;
        }
        if (entry.IsDirectory)
        {
            await panel.LoadAsync(entry.FullPath, selectName: "..");
            panel.FocusCurrent();
            return;
        }
        RememberDirectory(panel);
        if (ArchivePath.OpensOnEnter(entry.FullPath))
        {
            await OpenArchiveAsync(panel);
            return;
        }
        await OpenFileExternallyAsync(entry.FullPath, panel.OperationDirectory);
    }

}

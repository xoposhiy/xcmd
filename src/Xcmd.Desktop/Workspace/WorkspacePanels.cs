// @implements navigate-panels
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Workspace.Sources;

namespace Xcmd.Desktop.Workspace;

internal sealed record WorkspacePanels(PanelView Left, PanelView Right, Func<PanelView> GetActive, Action<PanelView> Activate) : IPanelSourcePanels
{
    internal PanelView Active => GetActive();
    internal PanelView Other(PanelView panel) => panel == Left ? Right : Left;

    PanelView IPanelSourcePanels.Active => Active;
    PanelView IPanelSourcePanels.Other(PanelView panel) => Other(panel);
    void IPanelSourcePanels.Activate(PanelView panel) => Activate(panel);
}

// @implements navigate-panels
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

internal sealed record WorkspacePanels(PanelView Left, PanelView Right, Func<PanelView> GetActive, Action<PanelView> Activate)
{
    internal PanelView Active => GetActive();
    internal PanelView Other(PanelView panel) => panel == Left ? Right : Left;
}

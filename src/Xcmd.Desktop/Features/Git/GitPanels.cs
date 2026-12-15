// @implements browse-history, open-other-panel
using Avalonia.Controls;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Features.Git;

/// <summary>Access to the two workspace panels: the active panel, the other panel and panel activation.</summary>
internal sealed record GitPanels(Func<PanelView> GetActive, Func<PanelView> GetOpposite, Action<PanelView> Activate);

/// <summary>The window services that Git history needs: the owner window, status output and panel load control.</summary>
internal sealed record GitHistoryHost(Window Owner, UiActions Ui, Func<bool> HasError, Action CancelPanelLoads);

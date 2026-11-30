// @implements RegisterShortcuts, OpenOtherPanel, RefreshEntries, MeasureFolders, OpenViewers
namespace Xcmd.Desktop.Features.Panels;

internal static class PanelShortcuts
{
    internal static readonly Shortcut ViewKey = new("F3"), RefreshKey = new("Ctrl+R");
    internal static readonly Shortcut LocateLeft = new("Ctrl+Left"), LocateRight = new("Ctrl+Right");
    internal static readonly Shortcut MeasureFolder = new("Space"), MeasureAll = new("Alt+Shift+Enter");
    internal static readonly Shortcut EscapeKey = new("Escape");
}

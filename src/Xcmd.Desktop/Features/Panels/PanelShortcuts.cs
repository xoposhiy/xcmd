// @implements register-shortcuts, open-other-panel, refresh-entries, measure-folders, open-viewers
namespace Xcmd.Desktop.Features.Panels;

internal static class PanelShortcuts
{
    internal static readonly Shortcut ViewKey = new("F3"), RefreshKey = new("Ctrl+R");
    internal static readonly Shortcut LegacyInspectorKey = new("Shift+F3");
    internal static readonly Shortcut FindKey = new("Alt+F7");
    internal static readonly Shortcut LocateLeft = new("Ctrl+Left"), LocateRight = new("Ctrl+Right");
    internal static readonly Shortcut MeasureFolder = new("Space"), MeasureAll = new("Alt+Shift+Enter");
    internal static readonly Shortcut EscapeKey = new("Escape");
}

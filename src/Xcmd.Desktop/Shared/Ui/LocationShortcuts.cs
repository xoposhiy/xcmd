// @implements RegisterShortcuts, RecentLocations, FavoriteLocations
using Avalonia.Input;

namespace Xcmd.Desktop.Shared.Ui;

internal static class LocationShortcuts
{
    public static readonly Shortcut Favorites = new("Ctrl+D", matchPhysical: true);
    public static readonly Shortcut History = new("Alt+Down");
}

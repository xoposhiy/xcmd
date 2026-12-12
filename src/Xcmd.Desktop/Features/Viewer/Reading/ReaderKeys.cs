// @implements read-working-file-diff, open-viewers, quick-view-file
namespace Xcmd.Desktop.Features.Viewer.Reading;

internal static class ReaderKeys
{
    internal static readonly Shortcut QuickViewFocus = new("Ctrl+Tab");
    internal static readonly Shortcut DiffKey = new("Ctrl+D", matchPhysical: true);
    internal static readonly Shortcut NextChangeKey = new("Ctrl+PageDown"), PreviousChangeKey = new("Ctrl+PageUp");
    internal static readonly Shortcut PreviousFileKey = new("Alt+Left"), NextFileKey = new("Alt+Right");
}

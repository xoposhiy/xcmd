// @implements open-viewers, quick-view-file, choose-view-mode, read-large-files, find-viewer-text, follow-log, open-viewed-file, read-working-file-diff, report-highlighting
using Avalonia.Input;
using Xcmd.Core.Reader;

namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer
{
    private bool editKeyHeld;

    private void OnViewerKeyUp(object? sender, KeyEventArgs e)
    {
        if (ReaderShortcuts.EditKey.IsKey(e))
            editKeyHeld = false;
        if (e.Key is not (Key.LeftAlt or Key.RightAlt))
            return;
        altSearchArmed = false;
        e.Handled = true;
    }

    internal void ResetKeys()
    {
        editKeyHeld = false;
        diffKeyHeld = false;
        altSearchArmed = false;
        suppressSearchText = false;
    }

    private void OnViewerKey(object? sender, KeyEventArgs e)
    {
        if (ReaderShortcuts.HandleKey(this, e))
            e.Handled = true;
    }

    internal static partial class ReaderShortcuts
    {
        internal static bool HandleKey(FileViewer reader, KeyEventArgs e)
        {
            if (reader.feedback.IsActive)
                return false;
            if (Route(reader, ViewerScope.Early, e) || HandleSearchStart(reader, e))
                return true;
            if (reader.Commands.IsOpen || reader.Mode == FileViewMode.Structured && reader.TextContent.ContextMenu?.IsOpen == true)
                return false;
            return HandleReaderKey(reader, e);
        }

        private static bool HandleReaderKey(FileViewer reader, KeyEventArgs e)
        {
            if (Route(reader, ViewerScope.Close, e) || reader.structuredReader.HandleKey(e) || Route(reader, ViewerScope.File, e))
                return true;
            if (reader.slice == null)
                return false;
            if (Route(reader, ViewerScope.Search, e))
                return true;
            return !reader.Search.IsKeyboardFocusWithin && (Route(reader, ViewerScope.Reading, e) || reader.HandleReadingKey(e));
        }
    }
}

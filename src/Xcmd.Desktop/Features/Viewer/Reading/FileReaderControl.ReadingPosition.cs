// @implements open-viewers, read-large-files, follow-log, read-working-file-diff
using Avalonia.Controls;
using Xcmd.Core.Reader;

namespace Xcmd.Desktop.Features.Viewer.Reading;

public abstract partial class FileReaderControl
{
    private protected void UpdateReadingPosition()
    {
        if (slice == null || Mode == FileViewMode.Image || textScroll == null || presenter == null)
            return;
        if (structuredReader.IsActive)
            UpdateStructuredProgress();
        else if (diff != null)
            UpdateDiffReadingPosition();
        else
            UpdatePageReadingPosition(slice, textScroll);
    }

    private void UpdatePageReadingPosition(FileSlice page, ScrollViewer scroll)
    {
        var visible = VisibleCharacters();
        FirstVisibleByte = ByteAtCharacter(visible.First);
        VisibleEnd = Math.Clamp(ByteAtCharacter(visible.End), 0, FileLength);
        var atBottom = scroll.Offset.Y >= Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height) - 1;
        if (!page.HasNext && atBottom)
            VisibleEnd = FileLength;
        previousPage.IsEnabled = FirstVisibleByte > 0;
        nextPage.IsEnabled = VisibleEnd < FileLength;
        readingStatus.Text = PageReadingStatus();
        ToolTip.SetTip(readingStatus, readingStatus.Text);
        Progress.Text = $"{ViewedPercent:0.0}%";
        UpdateFileScrollbar(FirstVisibleByte, Math.Max(1, VisibleEnd - FirstVisibleByte), FileLength);
    }

    private string PageReadingStatus()
    {
        var encoding = Mode == FileViewMode.Text ? selectedEncoding.CodePage > 0 ? selectedEncoding.Label + " (Manual)" : detected.Description : "ASCII bytes";
        var status = $"{(IsArchiveReport ? "Archive report" : Mode.ToString())}{(automaticMode ? " (Auto)" : "")} · {encoding} · Wrap {(Mode == FileViewMode.Text && wrapLines ? "on" : "off")} · {VisibleEnd:N0}/{FileLength:N0} bytes";
        if (IsFollowing)
            status += " · Following";
        if (Mode == FileViewMode.Text && !IsArchiveReport)
            status += " · " + SyntaxStatus;
        if (indexingStructured)
            status += " · Indexing JSON…";
        return status;
    }

    private protected void UpdateFileScrollbar(long firstByte, long visibleBytes, long length)
    {
        updatingScroll = true;
        FileScroll.Maximum = Math.Max(0, length - visibleBytes);
        FileScroll.ViewportSize = visibleBytes;
        FileScroll.LargeChange = visibleBytes;
        FileScroll.SmallChange = Math.Max(1, visibleBytes / 30);
        FileScroll.Value = Math.Min(FileScroll.Maximum, firstByte);
        updatingScroll = false;
    }

    private protected void UpdateStructuredProgress()
    {
        if (!structuredReader.TryReadPosition(out var first, out var end, out var previous, out var next))
            return;
        FirstVisibleByte = first;
        VisibleEnd = end;
        previousPage.IsEnabled = previous;
        nextPage.IsEnabled = next;
        Progress.Text = $"{ViewedPercent:0.0}%";
        UpdateFileScrollbar(FirstVisibleByte, Math.Max(1, VisibleEnd - FirstVisibleByte), FileLength);
    }
}

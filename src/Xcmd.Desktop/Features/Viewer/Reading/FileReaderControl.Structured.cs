// @implements choose-view-mode, read-large-files
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Viewer.Structured;
using Xcmd.Infrastructure.Text;

namespace Xcmd.Desktop.Features.Viewer.Reading;

public abstract partial class FileReaderControl
{
    private protected readonly StructuredJsonReader structuredReader;
    private protected bool indexingStructured;
    private protected bool jsonCandidate;
    private protected bool CanUseStructured => slice != null && !binaryFile && !IsArchiveReport;

    private protected ByteCursor CaptureByteCursor()
    {
        var cursor = structuredReader.IsActive ? structuredReader.CapturePosition()
            : Mode == FileViewMode.Text ? new ByteCursor(ByteAtCharacter(TextContent.CaretIndex),
                ByteAtCharacter(TextContent.SelectionStart), ByteAtCharacter(TextContent.SelectionEnd))
            : ByteCursor.At(FirstVisibleByte);
        if (!cursor.HasSelection && (cursor.Caret < FirstVisibleByte || cursor.Caret > VisibleEnd))
            return ByteCursor.At(FirstVisibleContentByte());
        return cursor;
    }

    private protected long FirstVisibleContentByte()
    {
        if (Mode != FileViewMode.Text || TextContent.Text is not { } text)
            return FirstVisibleByte;
        var (first, end) = VisibleCharacters();
        while (first < end && text[first] is ' ' or '\t' or '\r' or '\n')
            first++;
        return first < end ? ByteAtCharacter(first) : FirstVisibleByte;
    }

    private protected async Task EnterStructuredAsync(ByteCursor cursor, CancellationToken token)
    {
        if (!CanUseStructured || structuredReader.IsActive)
            return;
        indexingStructured = true;
        UpdateReadingPosition();
        try
        {
            var encoding = CurrentEncoding();
            BindScrolling();
            structuredReader.AttachViewport(textScroll, presenter);
            await structuredReader.OpenAsync(CurrentPath, encoding, cursor, token);
            if (structuredReader.IsActive)
                information.Text = $"{FileLength:N0} bytes · {encoding.WebName} · Structured JSON";
            UpdateControls();
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                indexingStructured = false;
                UpdateReadingPosition();
            }
        }
    }

    private protected void SetStructuredMode()
    {
        if (diff != null)
            ClearDiff();
        Mode = FileViewMode.Structured;
        automaticMode = false;
        UpdateControls();
    }

    private protected async Task LeaveStructuredAsync(FileViewMode mode, ByteCursor cursor, CancellationToken token)
    {
        var offset = Math.Max(0, cursor.Caret - FileSlice.PageSize / 4) / 4 * 4;
        var page = await files.ReadAsync(CurrentPath, offset, token);
        token.ThrowIfCancellationRequested();
        structuredReader.Reset();
        slice = page;
        Mode = mode;
        await RenderPageAsync(token);
        token.ThrowIfCancellationRequested();
        RestoreTopByte(cursor.Caret);
        if (mode == FileViewMode.Text && cursor.HasSelection)
        {
            TextContent.SelectionStart = CharacterInPage(page, cursor.Start);
            TextContent.SelectionEnd = CharacterInPage(page, cursor.End);
        }
    }

    private protected int CharacterInPage(FileSlice page, long offset)
    {
        var count = (int)Math.Clamp(offset - page.Offset, 0, page.Count);
        return ViewerText.Decode(new(page.Offset, offset, page.Bytes[..count]), CurrentEncoding()).Length;
    }

    private protected async Task RefreshStructuredAsync(CancellationToken token)
    {
        if (!structuredReader.IsActive)
            return;
        if (!await structuredReader.HasChangedAsync(CurrentPath, token))
            return;
        var cursor = CaptureByteCursor();
        ClearSearch(focus: false);
        await LeaveStructuredAsync(FileViewMode.Text, cursor, token);
        await EnterStructuredAsync(cursor, token);
    }
}

// @implements choose-view-mode, read-large-files
namespace Xcmd.Desktop.Features.Viewer.Structured;

/// <summary>The caret and the selection as byte offsets in the file.</summary>
internal readonly record struct ByteCursor(long Caret, long Start, long End)
{
    public static ByteCursor At(long offset) => new(offset, offset, offset);
    public bool HasSelection => Start != End;
}

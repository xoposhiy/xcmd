// @implements follow-log
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;

namespace Xcmd.Desktop.Features.Viewer.Reading;

public abstract partial class FileReaderControl
{
    private protected readonly DispatcherTimer followTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private protected MenuItem followItem = null!;
    public bool IsFollowing
    {
        get; private protected set;
    }

    private protected void ConfigureFollowing()
    {
        followTimer.Tick += async (_, _) =>
        {
            if (!IsFollowing || IsLoading || IsSearching || closed || feedback.IsActive || Commands.IsOpen)
                return;
            await RunAsync(RefreshTailAsync);
        };
    }

    private protected void ToggleFollowing()
    {
        if (IsFollowing)
        {
            PauseFollowing();
            return;
        }
        if (slice == null || diff != null || Mode is FileViewMode.Image or FileViewMode.Structured || ArchivePath.IsEntry(CurrentPath) || IsArchiveReport || IsDocumentReadOnly)
            return;
        ClearSearch();
        IsFollowing = true;
        followItem.IsChecked = true;
        followTimer.Start();
        Run(RefreshTailAsync);
    }

    private protected void PauseFollowing()
    {
        IsFollowing = false;
        followTimer.Stop();
        followItem.IsChecked = false;
        UpdateReadingPosition();
    }

    private protected async Task RefreshTailAsync(CancellationToken token)
    {
        var page = await files.ReadAsync(CurrentPath, long.MaxValue, token);
        token.ThrowIfCancellationRequested();
        if (!IsFollowing || closed)
            return;
        // Comparing the bounded tail also detects truncate/rewrite with the same final length.
        if (VisibleEnd == FileLength && slice != null && slice.Offset == page.Offset && slice.Length == page.Length && slice.Bytes.AsSpan().SequenceEqual(page.Bytes))
            return;
        slice = page;
        await RenderPageAsync(token);
        TextContent.CaretIndex = TextContent.Text?.Length ?? 0;
        TextContent.UpdateLayout();
        BindScrolling();
        if (textScroll != null)
            textScroll.Offset = new Vector(0, Math.Max(0, textScroll.Extent.Height - textScroll.Viewport.Height));
        UpdateReadingPosition();
    }
}

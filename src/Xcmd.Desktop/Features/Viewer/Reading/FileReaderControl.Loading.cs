// @implements open-viewers, quick-view-file, choose-view-mode, read-large-files, highlight-source, follow-log, inspect-archives, read-working-file-diff
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Viewer.Media;
using Xcmd.Infrastructure.Reader;
using Xcmd.Infrastructure.Text;

namespace Xcmd.Desktop.Features.Viewer.Reading;

public abstract partial class FileReaderControl
{
    public Task OpenAsync() => RunAsync(LoadFileAsync);

    internal async void Preview(string? path)
    {
        previewPath = path;
        if (HasFile)
        {
            await OpenAsync();
            return;
        }
        loading?.Cancel();
        loading = null;
        IsLoading = false;
        ResetFile();
        error.IsVisible = false;
        information.Text = "";
        readingStatus.Text = "Select a file to preview.";
        Progress.Text = "";
    }

    private protected async void Run(Func<CancellationToken, Task> action) => await RunAsync(action);

    private protected async Task RunAsync(Func<CancellationToken, Task> action)
    {
        loading?.Cancel();
        using var request = new CancellationTokenSource();
        loading = request;
        IsLoading = true;
        error.IsVisible = false;
        try
        {
            await action(request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            if (!closed && loading == request)
                ShowReadFailure(failure.Message);
        }
        finally { FinishRun(request); }
    }

    private void FinishRun(CancellationTokenSource request)
    {
        if (loading != request)
            return;
        loading = null;
        IsLoading = false;
        indexingStructured = false;
        if (closed)
            return;
        UpdateControls();
        UpdateReadingPosition();
    }

    internal void ShowReadFailure(string message)
    {
        ShowError(message);
        information.Text = "Could not load this view. Choose another mode or file.";
        if (slice != null)
            return;
        readingStatus.Text = IsEmbedded ? "Could not load file" : $"Could not load file · {ReaderKeys.PreviousFileKey.Gesture} / {ReaderKeys.NextFileKey.Gesture} changes file";
        Progress.Text = "—";
    }

    private protected async Task LoadFileAsync(CancellationToken token)
    {
        BeginFileLoad();
        if (!IsEmbedded)
            FocusReader();
        await ReadFileAsync(token);
        if (!IsEmbedded || IsKeyboardFocusWithin)
            FocusReader();
        await RefreshGitAsync(wantDiff: document?.OpenInDiff == true, reloadText: false, token);
    }

    private protected void BeginFileLoad()
    {
        ResetFile();
        information.Text = "Loading…";
        readingStatus.Text = "Loading…";
        Progress.Text = "…";
    }

    private protected async Task ReadFileAsync(CancellationToken token)
    {
        var path = CurrentPath;
        var page = await files.ReadAsync(path, 0, token);
        var encoding = await Task.Run(() => ViewerText.Detect(page.Bytes), token);
        token.ThrowIfCancellationRequested();
        IsArchiveReport = files.IsArchiveReport(path);
        if (IsArchiveReport)
            UpdateDocumentTitle();
        slice = page;
        detected = encoding;
        var rasterImage = ViewerText.IsImage(page.Bytes);
        SetImageAvailability(path, page.Length, rasterImage);
        var imageReady = CanUseImage && await PrepareImageAsync(token);
        token.ThrowIfCancellationRequested();
        binaryFile = rasterImage || ViewerText.IsBinary(page.Bytes, encoding.Encoding);
        jsonCandidate = !binaryFile && !IsArchiveReport && ViewerText.IsStructuredJsonCandidate(path, page, encoding.Encoding);
        Mode = imageReady ? FileViewMode.Image : binaryFile ? FileViewMode.Hex : FileViewMode.Text;
        automaticMode = true;
        await RenderPageAsync(token);
        token.ThrowIfCancellationRequested();
    }

    private protected void ResetFile()
    {
        PauseFollowing();
        structuredReader.Reset();
        ClearSearch(focus: false);
        ResetGitView();
        slice = null;
        TextContent.Text = "";
        ReleaseImage();
        TextContent.SetSyntax(null);
        syntaxLanguage = null;
        FirstVisibleByte = 0;
        VisibleEnd = 0;
        imageUnavailable = null;
        imageCandidate = false;
        binaryFile = false;
        jsonCandidate = false;
        IsArchiveReport = false;
        Mode = FileViewMode.Text;
        selectedEncoding = EncodingChoice.All[0];
        UpdateControls();
        UpdateDocumentTitle();
    }

    private protected void ReleaseImage()
    {
        image.Source = null;
        decodedImage?.Bitmap.Dispose();
        decodedImage = null;
    }

    private protected Task NavigateAsync(int delta)
    {
        if (index + delta < 0 || index + delta >= paths.Length)
            return Task.CompletedTask;
        index += delta;
        return OpenAsync();
    }

    private protected Task OpenSpecializedViewAsync(CancellationToken token) =>
        SpecializedMode is { } mode ? ChangeModeAsync(mode, token) : Task.CompletedTask;

    private protected FileViewMode? SpecializedMode => CanUseImage ? FileViewMode.Image :
        CanUseStructured && (jsonCandidate || structuredReader.IsActive) ? FileViewMode.Structured : null;

    private protected async Task ChangeModeAsync(FileViewMode mode, CancellationToken token)
    {
        PauseFollowing();
        if (IsArchiveReport && mode != FileViewMode.Text)
            return;
        if (mode == FileViewMode.Structured)
        {
            await SwitchToStructuredAsync(token);
            return;
        }
        if (mode == FileViewMode.Image && (!CanUseImage || !await PrepareImageAsync(token)))
            return;
        if (structuredReader.IsActive)
        {
            var cursor = CaptureByteCursor();
            ClearSearch();
            await LeaveStructuredAsync(mode, cursor, token);
            FocusReader();
            return;
        }
        await SwitchPageModeAsync(mode, token);
    }

    private async Task SwitchToStructuredAsync(CancellationToken token)
    {
        if (structuredReader.IsActive)
            return;
        ClearSearch(focus: false);
        await EnterStructuredAsync(CaptureByteCursor(), token);
        FocusReader();
    }

    private async Task SwitchPageModeAsync(FileViewMode mode, CancellationToken token)
    {
        ClearSearch();
        var anchor = FirstVisibleByte;
        if (diff != null)
            await ReloadTextAsync(anchor, token);
        Mode = mode;
        automaticMode = false;
        if (slice == null)
            slice = await files.ReadAsync(CurrentPath, 0, token);
        await RenderPageAsync(token);
        FocusReader();
    }

    private protected async Task LoadPageAsync(long offset, CancellationToken token)
    {
        if (structuredReader.IsActive)
        {
            structuredReader.Seek(offset);
            return;
        }
        if (Mode == FileViewMode.Image)
            return;
        var page = await files.ReadAsync(CurrentPath, Math.Max(0, offset), token);
        token.ThrowIfCancellationRequested();
        slice = page;
        await RenderPageAsync(token);
    }

    private protected async Task RenderPageAsync(CancellationToken token)
    {
        if (slice == null)
            return;
        UpdateControls();
        if (Mode == FileViewMode.Image)
        {
            await RenderImageAsync(token);
            return;
        }
        var page = slice;
        var mode = Mode;
        var choice = selectedEncoding;
        var encoding = choice is { CodePage: > 0 } ? ViewerText.GetEncoding(choice.CodePage) : detected.Encoding;
        var text = await Task.Run(() => mode == FileViewMode.Text ? ViewerText.Decode(page, encoding) : ViewerText.FormatBytes(page, mode == FileViewMode.Hex), token);
        token.ThrowIfCancellationRequested();
        TextContent.Text = text;
        TextContent.CaretIndex = 0;
        await HighlightPageAsync(token);
        token.ThrowIfCancellationRequested();
        var format = mode == FileViewMode.Text ? (choice is { CodePage: > 0 } ? choice.Label + " (manual)" : detected.Description) : mode + " · Byte offsets in hex";
        information.Text = $"{page.Length:N0} bytes · {format}\n{(page.Length == 0 ? "Empty file" : $"Bytes {page.Offset:N0}–{page.Offset + page.Count - 1:N0}")} · {PageDescription(page)}";
        BindScrolling();
        UpdateReadingPosition();
    }

    private protected async Task RenderImageAsync(CancellationToken token)
    {
        if (decodedImage == null && !await PrepareImageAsync(token))
            return;
        if (decodedImage == null)
            return;
        image.Source = decodedImage.Bitmap;
        information.Text = $"{FileLength:N0} bytes · {decodedImage.Description}";
        VisibleEnd = FileLength;
        readingStatus.Text = $"Image{(automaticMode ? " (Auto)" : "")} · {decodedImage.Description}";
        Progress.Text = "100%";
    }

    private protected void SetImageAvailability(string path, long length, bool rasterImage)
    {
        imageCandidate = rasterImage || (!IsArchiveReport && ViewerImage.IsSvgPath(path));
        if (imageCandidate && length > ViewerFiles.MaximumImageBytes)
            imageUnavailable = "Image preview is limited to 32 MiB. Use Open externally for this image.";
    }

    private protected bool CanUseImage => imageCandidate && imageUnavailable == null && slice?.Length <= ViewerFiles.MaximumImageBytes;

    private protected async Task<bool> PrepareImageAsync(CancellationToken token)
    {
        if (decodedImage != null)
            return true;
        try
        {
            var path = CurrentPath;
            var bytes = await files.ReadImageAsync(path, token);
            var decoded = await Task.Run(() => ViewerImage.Decode(path, bytes), token);
            if (token.IsCancellationRequested)
            {
                decoded.Bitmap.Dispose();
                token.ThrowIfCancellationRequested();
            }
            decodedImage = decoded;
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            imageUnavailable = failure.Message;
            return false;
        }
    }

    private static string PageDescription(FileSlice page) => page.Length <= FileSlice.PageSize ? "Whole file"
        : $"Page {page.Offset / FileSlice.PageSize + 1:N0}/{(page.Length - 1) / FileSlice.PageSize + 1:N0} · 16 KiB per page";
}

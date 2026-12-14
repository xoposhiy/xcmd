// @implements read-working-file-diff, read-diff
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.Viewer.Diff;
using Xcmd.Infrastructure.Reader;

namespace Xcmd.Desktop.Features.Viewer.Reading.Differences;

public abstract partial class DiffReaderControl : FileReaderControl
{
    private protected DiffReaderControl(string[] paths, int index, IViewerFiles files, FeedbackController feedback, ViewerDocument? document)
        : base(paths, index, files, feedback, document) { }

    private protected readonly ViewerGitDiff gitDiff = new();
    private protected readonly ViewerDiffOverlay diffOverlay = new ViewerDiffOverlay().WithFeedbackId("FileViewer.diffOverlay");
    private protected readonly ViewerGitStatusLabel gitStatus = new ViewerGitStatusLabel(ReaderKeys.DiffKey.Keys).WithFeedbackId("FileViewer.gitStatus");
    private protected bool diffKeyHeld;
    private protected bool pendingDiffKey;
    private protected MenuItem diffItem = null!;
    private protected MenuItem nextChange = null!;
    private protected MenuItem previousChange = null!;
    private protected bool CanReadGitStatus => HasFile && (document is null or { IsWorkingFile: true }) && !ArchivePath.IsEntry(CurrentPath);
    private bool DiffAvailable => CanShowDiff(gitFile);

    private protected override bool CanShowDiff(ViewerGitFile? file) =>
        (file?.IsTracked == true || file?.Status == ViewerGitStatus.Snapshot) && slice != null && Mode == FileViewMode.Text && !IsArchiveReport && !binaryFile;

    private protected Grid BuildStatusBar()
    {
        var status = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") }.WithFeedbackId("FileViewerWindow.BuildContent.2");
        Grid.SetColumn(readingStatus, 1);
        Grid.SetColumn(feedbackStatus, 1);
        status.Children.Add(gitStatus);
        status.Children.Add(readingStatus);
        status.Children.Add(feedbackStatus);
        gitStatus.ToggleRequested += ToggleDiff;
        return status;
    }

    private protected void UpdateDiffCommands()
    {
        diffItem.IsVisible = DiffAvailable || diff != null;
        var action = diff == null ? "Show Diff" : "Show Text";
        diffItem.Header = action;
        gitStatus.SetAction(diffItem.IsVisible ? action : null);
        nextChange.IsVisible = previousChange.IsVisible = diff != null;
        nextChange.IsEnabled = previousChange.IsEnabled = diff?.Changes.Length > 0;
    }

    private protected override void ResetGitView()
    {
        ClearDiff();
        gitFile = null;
        pendingDiffKey = false;
        ShowGitStatus(!HasFile ? null : CanReadGitStatus ? "Checking status…" : document != null ? "Snapshot" : "Archive entry");
    }

    private protected void ShowGitStatus(string? status)
    {
        gitStatus.Text = status == null ? null : "Git: " + status;
        gitStatus.IsVisible = status != null;
    }

    private static string StatusText(ViewerGitStatus status) => status switch
    {
        ViewerGitStatus.OutsideRepository => "Outside repository",
        ViewerGitStatus.NotTracked => "Not tracked",
        ViewerGitStatus.PartiallyStaged => "Partially staged",
        ViewerGitStatus.Unavailable => "Status unavailable",
        _ => status.ToString()
    };

    internal void RefreshAfterActivation()
    {
        if (structuredReader.IsActive)
        {
            if (!IsLoading && !IsSearching && !closed && !feedback.IsActive)
                Run(async token =>
                {
                    await RefreshStructuredAsync(token);
                    await RefreshGitAsync(wantDiff: false, reloadText: false, token);
                });
            return;
        }
        if (CanReadGitStatus && slice != null && !IsLoading && !IsSearching && !closed && !feedback.IsActive)
            Run(token => RefreshGitAsync(diff != null, reloadText: !IsFollowing, token));
    }

    private protected override async Task RefreshGitAsync(bool wantDiff, bool reloadText, CancellationToken token)
    {
        if (!CanReadGitStatus && document?.CommitComparison == null)
            return;
        var anchor = FirstVisibleByte;
        var status = document?.CommitComparison == null ? await ReadGitStatusAsync(token) : new ViewerGitFile(ViewerGitStatus.Snapshot);
        token.ThrowIfCancellationRequested();
        wantDiff |= pendingDiffKey;
        pendingDiffKey = false;
        if (wantDiff && CanShowDiff(status) && await TryShowDiffAsync(status, anchor, token))
            return;
        if (diff != null || reloadText)
            await ReloadTextAsync(anchor, token);
        token.ThrowIfCancellationRequested();
        SetGitState(status);
        UpdateDiffCommands();
    }

    private protected void SetGitState(ViewerGitFile status)
    {
        gitFile = status;
        ShowGitStatus(document?.CommitComparison is { } comparison ? comparison.Change.Description + " in commit" : StatusText(status.Status));
    }

    private protected async Task<ViewerGitFile> ReadGitStatusAsync(CancellationToken token)
    {
        try
        {
            return await gitDiff.StatusAsync(CurrentPath, token);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new(ViewerGitStatus.Unavailable);
        }
    }

    private protected override async Task<bool> TryShowDiffAsync(ViewerGitFile status, long anchor, CancellationToken token)
    {
        ViewerDiffDisplay display;
        try
        {
            var comparison = document?.CommitComparison is { } commit
                ? await gitDiff.CompareCommitAsync(commit, CurrentPath, selectedEncoding.CodePage, token)
                : await gitDiff.CompareAsync(status, CurrentPath, selectedEncoding.CodePage, token);
            display = await Task.Run(() => new ViewerDiffDisplay(comparison, token), token);
            await display.HighlightAsync(highlighter, CurrentPath, syntaxLanguage, token);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            ShowError("Could not show diff. " + failure.Message);
            return false;
        }
        token.ThrowIfCancellationRequested();

        var previous = diff;
        var unchanged = previous != null && previous.Text == display.Text && previous.Changes.SequenceEqual(display.Changes);
        diff = display;
        SetGitState(status);
        ClearDiffHint();
        if (unchanged)
        {
            TextContent.SetSyntax(display.SyntaxPage(diffPageStart, diffPageLength));
            UpdateReadingPosition();
        }
        else
        {
            diffNavigationPosition = diffMatchPosition = null;
            ApplyDiffAppearance();
            PlaceDiff(display.PositionAtWorkingOffset(anchor), force: true);
        }
        UpdateControls();
        return true;
    }

    private protected override async Task ReloadTextAsync(long anchor, CancellationToken token)
    {
        var wasDiff = diff != null;
        if (wasDiff)
        {
            ClearSearch(focus: false);
            ClearDiff();
        }
        var offset = wasDiff ? Math.Max(0, anchor - FileSlice.PageSize / 4) / 4 * 4 : ByteOffset;
        var page = await files.ReadAsync(CurrentPath, offset, token);
        token.ThrowIfCancellationRequested();
        if (!wasDiff && slice is { } previous && previous.Length == page.Length && previous.Bytes.AsSpan().SequenceEqual(page.Bytes))
            return;
        slice = page;
        if (Mode == FileViewMode.Image)
            ReleaseImage();
        await RenderPageAsync(token);
        token.ThrowIfCancellationRequested();
        if (Mode != FileViewMode.Image)
            RestoreTopByte(anchor);
    }

    private protected void ToggleDiff()
    {
        if (!DiffAvailable && diff == null)
            return;
        PauseFollowing();
        var anchor = FirstVisibleByte;
        ClearSearch();
        if (diff == null)
            Run(token => RefreshGitAsync(wantDiff: true, reloadText: false, token));
        else
            Run(token => ReloadTextAsync(anchor, token));
    }

    internal void HandleDiffKey(object? sender, KeyEventArgs e)
    {
        if (ReaderKeys.DiffKey.IsKey(e))
        {
            var repeat = diffKeyHeld;
            diffKeyHeld = true;
            if (ReaderKeys.DiffKey.Matches(e) && TryToggleDiffFromKey(repeat))
                e.Handled = true;
            return;
        }
        if (feedback.IsActive || Commands.IsOpen || diff == null
            || !ReaderKeys.PreviousChangeKey.Matches(e) && !ReaderKeys.NextChangeKey.Matches(e))
            return;
        MoveToChange(ReaderKeys.PreviousChangeKey.Matches(e));
        e.Handled = true;
    }

    internal void ReleaseDiffKey(object? sender, KeyEventArgs e)
    {
        if (!ReaderKeys.DiffKey.IsKey(e))
            return;
        var sawPress = diffKeyHeld;
        diffKeyHeld = false;
        // A system shortcut can consume the press while Windows still sends the release.
        if (!sawPress && ReaderKeys.DiffKey.Matches(e) && TryToggleDiffFromKey(repeat: false))
            e.Handled = true;
    }

    private protected bool TryToggleDiffFromKey(bool repeat)
    {
        if (feedback.IsActive || Commands.IsOpen)
            return false;
        var waitingForStatus = gitFile == null && IsLoading && CanReadGitStatus;
        if (!DiffAvailable && diff == null && !waitingForStatus)
            return false;
        if (!repeat)
        {
            if (waitingForStatus)
                pendingDiffKey = true;
            else
                ToggleDiff();
        }
        return true;
    }

    private protected override void ClearDiff()
    {
        if (diff == null)
            return;
        diff = null;
        diffPageStart = diffPageLength = 0;
        diffNavigationPosition = diffMatchPosition = null;
        ClearDiffHint();
        ApplyDiffAppearance();
    }

    private protected void ApplyDiffAppearance()
    {
        diffOverlay.IsVisible = diff != null;
        diffOverlay.ApplyTheme(activeTheme);
        TextContent.SetSyntaxTheme(activeTheme, diff == null ? null : diffOverlay.HighlightBackgrounds);
        TextContent.Padding = new Thickness(diff == null ? 10 : ViewerDiffOverlay.GutterWidth, 6);
        var brush = diff == null ? Brush.Parse(activeTheme.Background) : Brushes.Transparent;
        TextContent.Background = brush;
        TextContent.Foreground = diff == null ? Brush.Parse(activeTheme.Foreground) : diffOverlay.Foreground;
        TextContent.CaretBrush = TextContent.Foreground;
        foreach (var state in new[] { "", "Focused", "PointerOver", "Disabled" })
            TextContent.Resources["TextControlBackground" + state] = brush;
    }

    private protected void MoveToChange(bool backward)
    {
        if (diff == null)
            return;
        var origin = diffNavigationPosition ?? DiffTop;
        var changes = diff.Changes;
        var index = Array.BinarySearch(changes, origin);
        index = index < 0 ? ~index - (backward ? 1 : 0) : index + (backward ? -1 : diffNavigationPosition.HasValue ? 1 : 0);
        if (index < 0 || index >= changes.Length)
            return;
        diffNavigationPosition = changes[index];
        FocusReader();
        PlaceDiff(changes[index]);
    }

    private protected void UpdateDiffHint(object? sender, PointerEventArgs e) => diffOverlay.UpdateHint(TextContent, e, document?.CommitComparison != null);

    private protected override void ClearDiffHint() => diffOverlay.ClearHint(TextContent);
}

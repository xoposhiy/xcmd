// @implements read-working-file-diff, read-diff
using Avalonia.Input;

namespace Xcmd.Desktop.Features.Viewer.Reading.Differences;

public abstract partial class DiffReaderControl
{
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
}

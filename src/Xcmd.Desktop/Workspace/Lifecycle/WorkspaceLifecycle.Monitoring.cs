// @implements try-local-release, release-handoff, recent-locations, workspace-storage
using Avalonia.Controls;
using Xcmd.Core.Lifecycle;
using Xcmd.Infrastructure.Lifecycle;
using Xcmd.Infrastructure.Reader;

namespace Xcmd.Desktop.Workspace.Lifecycle;

public sealed partial class WorkspaceLifecycle
{
    private void StartMonitoring()
    {
        timer.Start();
        directoryUpdates.Start();
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        PendingWork = PollAsync();
        await PendingWork;
    }

    public async Task PollAsync()
    {
        if (checking || disposed || allowClose)
            return;
        window.RefreshUptime();
        ObserveDirectoryAttention();
        checking = true;
        try
        {
            if (closeRequested)
            {
                if (!window.IsBusy && !window.Left.IsCommitting && !window.Right.IsCommitting)
                    await SaveAndCloseAsync();
                return;
            }
            await CheckForUpdateAsync();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            UpdateError = error.Message;
            window.SetRestarting(false);
            window.SetUpdateMessage("Update failed. This version remains open.");
            window.Trace.Add(error.ToString());
        }
        finally { checking = false; }
    }

    private async Task CheckForUpdateAsync()
    {
        if (releases == null)
            return;
        var next = await releases.FindNextAsync();
        var canRestart = window.Readiness.CanRestart && saving.CurrentCount != 0;
        var pending = next != null && next.Id != failedRelease;
        window.SetUpdateReady(pending && !canRestart);
        if (pending && canRestart)
            await ReplaceProcessAsync(next!);
    }

    private async Task ReplaceProcessAsync(ReleaseInfo release)
    {
        var state = window.CaptureWorkspace();
        var viewers = window.CaptureViewers();
        var inspectors = window.CaptureInspectors();
        window.SetRestarting(true);
        window.SetUpdateMessage("Updating and restoring your session…");
        var handoff = Path.Combine(Path.GetDirectoryName(store.Path)!, "handoff", Guid.NewGuid().ToString("N"));
        var snapshot = new ViewerHandoffStore(handoff);
        try
        {
            await SaveAsync(state);
            if (viewers.Length > 0)
                await snapshot.SaveAsync(viewers, lifetime.Token);
            if (inspectors.Length > 0)
                await snapshot.SaveInspectorsAsync(inspectors, lifetime.Token);
            await restart.PrepareAsync(release, store.Path, handoff, lifetime.Token);
        }
        catch
        {
            failedRelease = release.Id;
            snapshot.Delete();
            throw;
        }
        allowClose = true;
        window.Close();
    }

    private void ObserveDirectoryAttention()
    {
        var now = DateTimeOffset.UtcNow;
        var readiness = window.Readiness;
        var visit = attention.Observe(window.ActivePanel.Session.DirectoryPath, now,
            window.IsActive && !readiness.Busy && !readiness.DialogOpen && !readiness.FeedbackActive && readiness.IdleFor < TimeSpan.FromMinutes(1));
        if (visit != null)
            window.DirectoryUsage.Visit(visit, now);
    }

    private void OnClosed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        timer.Stop();
        directoryUpdates.Dispose();
        lifetime.Cancel();
        window.FavoritesChanged -= OnFavoritesChanged;
        window.ViewerThemeChanged -= OnViewerThemeChanged;
        window.Closing -= OnClosing;
        window.Closed -= OnClosed;
        restoredViewers?.Delete();
    }
}

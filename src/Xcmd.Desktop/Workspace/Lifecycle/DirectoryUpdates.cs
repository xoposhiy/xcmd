// @implements refresh-entries, inspect-working-changes
using System.Diagnostics;
using Avalonia.Threading;
using Xcmd.Core.Browsing;
using Xcmd.Core.Repository;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.LocalFiles;

namespace Xcmd.Desktop.Workspace.Lifecycle;

public sealed class DirectoryUpdates : IDisposable
{
    private readonly CommanderWindow window;
    private readonly PanelUpdates[] panels;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool checking;
    private bool disposed;
    public Task PendingWork { get; private set; } = Task.CompletedTask;

    public DirectoryUpdates(CommanderWindow window)
    {
        this.window = window;
        panels = [new(this, window.Left), new(this, window.Right)];
        timer.Tick += async (_, _) => { PendingWork = PollAsync(); await PendingWork; };
    }

    public void Start() => timer.Start();
    private bool CanApply => !disposed && window.IsVisible && window.IsEnabled && !window.IsMenuOpen && !window.HasOpenDialog && !window.IsNameSearchActive &&
        !window.Feedback.IsActive && window.Left.EditingRow == null && window.Right.EditingRow == null;

    public async Task PollAsync()
    {
        if (checking || disposed)
            return;
        checking = true;
        try
        {
            foreach (var panel in panels)
            {
                if (disposed)
                    return;
                await panel.PollAsync();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            window.Trace.Add("Directory monitoring: " + error);
            window.SetUpdateMessage("A directory could not be updated. Retrying automatically.");
        }
        finally { checking = false; }
    }

    public void Dispose()
    {
        disposed = true;
        timer.Stop();
        foreach (var panel in panels)
            panel.Dispose();
    }

    private sealed class PanelUpdates(DirectoryUpdates owner, PanelView panel) : IDisposable
    {
        private DirectoryMonitor? monitor;
        private long appliedRevision;
        private long? lastGitRefresh;

        public async Task PollAsync()
        {
            var path = panel.Session.DirectoryPath;
            var liveGit = GitPath.IsLive(path);
            if (liveGit || panel.IsSearchResults || ArchivePath.IsEntry(path))
            {
                StopMonitoring();
                if (liveGit)
                    await RefreshGitAsync();
                return;
            }

            if (path.Length > 0)
                await RefreshDirectoryAsync(path);
        }

        private async Task RefreshDirectoryAsync(string path)
        {
            var current = MonitorFor(path);
            await current.ProbeAsync();
            if (!owner.CanApply || owner.window.IsBusy || !current.IsQuiet)
                return;

            var revision = current.Revision;
            if (revision == appliedRevision)
                return;
            if (await RefreshAsync(() => owner.CanApply))
                appliedRevision = revision;
        }

        private DirectoryMonitor MonitorFor(string path)
        {
            if (monitor?.Path == path)
                return monitor;
            StopMonitoring();
            appliedRevision = -1;
            monitor = new DirectoryMonitor(path);
            return monitor;
        }

        private async Task RefreshGitAsync()
        {
            if (owner.window.IsBusy || !CanRefreshGit())
                return;
            if (lastGitRefresh is long last && Stopwatch.GetElapsedTime(last) < TimeSpan.FromSeconds(3))
                return;
            lastGitRefresh = Stopwatch.GetTimestamp();
            await RefreshAsync(CanRefreshGit);
        }

        private bool CanRefreshGit() => owner.CanApply && !panel.HasCommitMessageFocus;

        private async Task<bool> RefreshAsync(Func<bool> canApply)
        {
            var applied = false;
            await owner.window.RunActionAsync(async () =>
            {
                applied = await panel.RefreshAsync(canApply, () => owner.window.ActivePanel == panel);
            });
            return applied;
        }

        private void StopMonitoring()
        {
            monitor?.Dispose();
            monitor = null;
        }

        public void Dispose() => StopMonitoring();
    }
}

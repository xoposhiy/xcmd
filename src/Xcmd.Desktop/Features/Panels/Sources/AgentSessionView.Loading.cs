// @implements navigate-panels, view-recent-agent-sessions
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Xcmd.Core.Sessions;

namespace Xcmd.Desktop.Features.Panels.Sources;

internal sealed partial class AgentSessionView
{
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Stopwatch focusTime = new();
    private readonly Dictionary<SessionAgent, string> errors = [];
    private readonly HashSet<SessionAgent> historyLoaded = [];
    private CancellationTokenSource? loading;
    private RecentAgentSessions sessions = new();
    private IAgentSessions? source;
    private SessionAgent[] agents = [];
    private bool focused;
    private bool refreshQueued;

    internal void Cancel()
    {
        source = null;
        ShowStatistics();
        loading?.Cancel();
        loading = null;
        refreshQueued = false;
        focused = false;
        poll.Stop();
        updatedTimeTimer.Stop();
    }

    internal Task LoadAsync(IAgentSessions reader, SessionAgent? filter, bool active)
    {
        Cancel();
        source = reader;
        agents = filter.HasValue ? [filter.Value] : [SessionAgent.ClaudeCode, SessionAgent.Codex];
        Heading.Text = filter.HasValue ? AgentSession.AgentName(filter.Value) + " sessions" : "All Agent Sessions";
        sessions = new();
        Table.ItemsSource = sessions.Rows;
        errors.Clear();
        historyLoaded.Clear();
        userSelected = false;
        status.Text = "Loading sessions…";
        ToolTip.SetTip(status, null);
        updatedTimeTimer.Start();
        WatchFocus(active);
        return ReadAsync(SessionListScope.History);
    }

    internal void SetRefreshFocus(bool active, bool windowReturned = false)
    {
        if (source == null)
            return;
        if (windowReturned)
            UpdateTimes?.Invoke();
        var gained = active && !focused;
        if (active != focused)
            WatchFocus(active);
        if (!active && !windowReturned)
            refreshQueued = false;
        if (gained || windowReturned)
            _ = RefreshRecentAsync();
    }

    private void WatchFocus(bool active)
    {
        focused = active;
        if (active)
        {
            focusTime.Restart();
            poll.Start();
        }
        else
            poll.Stop();
    }

    private async void PollRecent(object? sender, EventArgs e)
    {
        if (focusTime.Elapsed >= TimeSpan.FromMinutes(5))
        {
            poll.Stop();
            return;
        }
        if (focused && loading == null)
            await RefreshRecentAsync();
    }

    private Task RefreshRecentAsync()
    {
        if (loading == null)
            return ReadAsync(SessionListScope.Recent);
        refreshQueued = true;
        return Task.CompletedTask;
    }

    private async Task ReadAsync(SessionListScope scope)
    {
        if (source is not { } reader)
            return;
        using var request = new CancellationTokenSource();
        loading = request;
        var progress = new AgentReadProgress(reader, scope, request) { Pending = agents.Length };
        try
        {
            await Task.WhenAll(agents.Select(agent => ReadAgentAsync(agent, progress)));
        }
        finally { if (loading == request) loading = null; }
        if (request.IsCancellationRequested || !refreshQueued)
            return;
        refreshQueued = false;
        await ReadAsync(SessionListScope.Recent);
    }

    private async Task ReadAgentAsync(SessionAgent agent, AgentReadProgress progress)
    {
        try
        {
            var needHistory = !historyLoaded.Contains(agent);
            if (progress.Scope == SessionListScope.Recent && !needHistory)
            {
                needHistory = await ReadRecentAgentAsync(agent, progress);
                if (progress.Request.IsCancellationRequested)
                    return;
            }
            if (needHistory)
                await ReadAgentHistoryAsync(agent, progress);
            errors.Remove(agent);
        }
        catch (OperationCanceledException) when (progress.Request.IsCancellationRequested) { return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (progress.Request.IsCancellationRequested)
                return;
            errors[agent] = AgentSession.AgentName(agent) + ": " + error.Message;
        }
        progress.Pending--;
        UpdateReadStatus(progress);
    }

    private async Task<bool> ReadRecentAgentAsync(SessionAgent agent, AgentReadProgress progress)
    {
        var recent = new List<AgentSession>();
        await progress.Reader.ListAsync(agent, progress.Scope, rows =>
        {
            recent.AddRange(rows);
            return Task.CompletedTask;
        }, progress.Request.Token);
        if (progress.Request.IsCancellationRequested)
            return false;
        var needHistory = sessions.HasGapBefore(agent, recent);
        UpdateRows(() =>
        {
            sessions.AddPage(recent);
            sessions.Reconcile(agent, recent, SessionListScope.Recent);
        }, preserveSelection: true);
        return needHistory;
    }

    private async Task ReadAgentHistoryAsync(SessionAgent agent, AgentReadProgress progress)
    {
        historyLoaded.Remove(agent);
        var seen = new List<AgentSession>();
        await progress.Reader.ListAsync(agent, SessionListScope.History, async rows =>
        {
            seen.AddRange(rows);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (progress.Request.IsCancellationRequested)
                    return;
                UpdateRows(() => sessions.AddPage(rows), preserveSelection: progress.Scope == SessionListScope.Recent);
                UpdateReadStatus(progress);
            });
        }, progress.Request.Token);
        if (progress.Request.IsCancellationRequested)
            return;
        UpdateRows(() => sessions.Reconcile(agent, seen, SessionListScope.History), preserveSelection: progress.Scope == SessionListScope.Recent);
        historyLoaded.Add(agent);
    }

    private void UpdateReadStatus(AgentReadProgress progress)
    {
        var count = sessions.Rows.Count switch
        {
            0 when progress.Pending == 0 && errors.Count == 0 => "No sessions found",
            1 => "1 session",
            var total => $"{total:N0} sessions"
        };
        var text = progress.Scope == SessionListScope.History && progress.Pending > 0 ? count + " · Loading…" : count;
        status.Text = string.Join(" · ", errors.Values.Prepend(text));
        ToolTip.SetTip(status, status.Text);
    }

    private sealed record AgentReadProgress(IAgentSessions Reader, SessionListScope Scope, CancellationTokenSource Request)
    {
        internal int Pending
        {
            get; set;
        }
    }
}

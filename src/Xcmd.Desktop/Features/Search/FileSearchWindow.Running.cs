// @implements find-files, find-file-text, prioritize-search, inspect-search-scope, control-search
using Xcmd.Core.Browsing;
using Xcmd.Infrastructure.FileSearch;

namespace Xcmd.Desktop.Features.Search;

public sealed partial class FileSearchWindow
{
    public void StartSearch()
    {
        var query = CaptureQuery();
        if (!AcceptQuery(query) || IsSearching && query == activeQuery)
            return;
        nameHistory.Close();
        textHistory.Close();
        nameHistory.Add(query.Name);
        textHistory.Add(query.Text);
        activeQuery = query;
        pendingQuery.IsVisible = false;
        var previous = RetireSearchAsync();
        var request = new CancellationTokenSource();
        cancellation = request;
        ClearResults();
        stop.IsEnabled = true;
        status.Text = "Searching project files…";
        Completion = RunSearchAsync(previous, query, request);
        Results.Focus();
    }

    private bool AcceptQuery(FileSearchQuery query)
    {
        try
        {
            query.Validate();
        }
        catch (ArgumentException error)
        {
            invalidQuery = query;
            queryError.Text = error.Message;
            queryError.IsVisible = true;
            return false;
        }
        invalidQuery = null;
        queryError.IsVisible = false;
        return true;
    }

    private void ClearResults()
    {
        search = null;
        fatalFailure = null;
        results.Clear();
        incoming = new();
        details.Text = "";
        expanded = false;
        expand.IsVisible = false;
        deferredShown = failuresShown = -1;
        deferredDetails.IsVisible = failureDetails.IsVisible = false;
    }

    private async Task RunSearchAsync(Task previous, FileSearchQuery query, CancellationTokenSource request)
    {
        await previous;
        try
        {
            if (request.IsCancellationRequested)
                return;
            source = new FileSearchSource(query.Root, cacheRoot);
            var queue = incoming;
            var session = new FileSearchSession(query, source, result => { if (!request.IsCancellationRequested) queue.Enqueue(result); });
            if (cancellation == request)
                search = session;
            await Task.Run(() => session.RunAsync(false, request.Token));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (!closed && cancellation == request)
                fatalFailure = new(query.Root, error.Message, "Read", !query.RootIsFile);
        }
        finally
        {
            if (!closed && cancellation == request)
                FinishRun(request);
        }
    }

    private void FinishRun(CancellationTokenSource request)
    {
        Flush();
        stop.IsEnabled = false;
        if (request.IsCancellationRequested)
            status.Text = $"Stopped · {results.Count:N0} matches · Search is incomplete";
    }

    public void Stop()
    {
        cancellation?.Cancel();
        Flush();
        stop.IsEnabled = false;
        status.Text = $"Stopped · {results.Count:N0} matches · Search is incomplete";
    }

    public void Expand()
    {
        if (expanded || cancellation == null || search == null)
            return;
        expanded = true;
        expand.IsEnabled = false;
        status.Text = "Skipped files will be searched after the current files…";
        Completion = ExpandAsync(Completion, search, cancellation);
    }

    private async Task ExpandAsync(Task previous, FileSearchSession session, CancellationTokenSource request)
    {
        await previous;
        if (!request.IsCancellationRequested)
            await Task.Run(() => session.RunAsync(true, request.Token));
        if (!closed && cancellation == request)
            Flush();
    }

    private async Task RetireSearchAsync()
    {
        var previous = Completion;
        var oldSource = source;
        source = null;
        var request = cancellation;
        cancellation = null;
        request?.Cancel();
        await previous;
        if (oldSource != null)
            await Task.Run(oldSource.Dispose);
        request?.Dispose();
    }

    private void Flush()
    {
        if (closed)
            return;
        for (var index = 0; index < 300 && incoming.TryDequeue(out var result); index++)
            results.Add(result);
        if (Results.SelectedIndex < 0 && results.Count > 0)
            Results.SelectedIndex = 0;
        toPanel.IsEnabled = results.Count > 0;
        if (search == null)
            return;
        IReadOnlyList<SearchFailure> failures = fatalFailure == null ? search.Failures : search.Failures.Append(fatalFailure).ToArray();
        UpdateCoverageDetails(failures);
        var state = SearchStatus(failures.Count);
        status.Text = ProgressText(state, failures.Count);
        expand.IsVisible = search.DeferredCount > 0;
        UpdateDeferredSummary();
        expand.IsEnabled = !expanded && cancellation?.IsCancellationRequested == false;
        stop.IsEnabled = search.IsRunning;
    }

    private string ProgressText(string state, int failures)
    {
        var message = $"{state} · {search!.ResultCount:N0} matches · {search.Visited:N0} checked";
        if (search.DeferredCount > 0)
            message += $" · {search.DeferredCount:N0} skipped";
        if (failures > 0)
            message += $" · {failures:N0} locations could not be searched";
        return message;
    }

    private string SearchStatus(int failures)
    {
        if (cancellation?.IsCancellationRequested == true || search!.Stopped)
            return "Stopped · Search is incomplete";
        if (search.Limited)
            return "Search limit reached · Narrow the query";
        if (search.IsRunning)
            return expanded ? "Searching all files…" : "Searching project files…";
        return failures > 0 ? "Search finished with incomplete coverage" : "Complete";
    }
}

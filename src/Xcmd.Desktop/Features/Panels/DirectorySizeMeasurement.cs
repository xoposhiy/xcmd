// @implements measure-folders
using Xcmd.Core.Browsing;

namespace Xcmd.Desktop.Features.Panels;

internal sealed class DirectorySizeMeasurement(Action<string> showStatus)
{
    private CancellationTokenSource? currentScan;
    private PanelView? measuredPanel;

    public bool IsRunning => currentScan != null;

    public void Cancel() => currentScan?.Cancel();

    public void CancelFor(PanelView panel)
    {
        if (panel == measuredPanel)
            Cancel();
    }

    public async Task ToggleAllAsync(PanelView panel)
    {
        if (currentScan != null)
        {
            Cancel();
            return;
        }
        var entries = panel.Rows.Select(row => row.Entry).Where(entry => entry.IsDirectory && !entry.IsParent).ToArray();
        if (entries.Length == 0)
        {
            showStatus("No child directories to measure.");
            return;
        }
        await MeasureAsync(panel, entries);
    }

    public async Task MeasureAsync(PanelView panel, FileEntry[] entries)
    {
        using var cancellation = new CancellationTokenSource();
        currentScan = cancellation;
        measuredPanel = panel;
        var request = new MeasurementRequest
        {
            Panel = panel,
            Entries = entries,
            Directory = panel.Session.DirectoryPath,
            Calculator = new DirectorySizeCalculator(panel.Session.FileSystem),
            CancellationToken = cancellation.Token
        };
        try
        {
            await MeasureEntriesAsync(request);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            showStatus("Folder size calculation canceled.");
        }
        finally
        {
            currentScan = null;
            measuredPanel = null;
        }
    }

    private async Task MeasureEntriesAsync(MeasurementRequest request)
    {
        var completed = 0;
        var incomplete = 0;
        var links = 0;
        foreach (var entry in request.Entries)
        {
            showStatus($"Folder sizes: {completed}/{request.Entries.Length} · {entry.Name} · Esc cancels");
            var result = entry.IsLink ? new DirectorySize(0, 0, 1, 0) : await request.Calculator.CalculateAsync(entry.FullPath, request.CancellationToken);
            request.CancellationToken.ThrowIfCancellationRequested();
            if (request.Panel.Session.DirectoryPath != request.Directory)
                return;
            request.Panel.SetDirectorySize(new(entry.Name, result, DateTimeOffset.UtcNow));
            completed++;
            if (result.Incomplete)
                incomplete++;
            links += result.SkippedLinks;
        }
        showStatus($"Folder sizes: {completed} calculated · {incomplete} incomplete · {links} links skipped");
    }

    private sealed class MeasurementRequest
    {
        internal required PanelView Panel
        {
            get; init;
        }
        internal required FileEntry[] Entries
        {
            get; init;
        }
        internal required string Directory
        {
            get; init;
        }
        internal required DirectorySizeCalculator Calculator
        {
            get; init;
        }
        internal required CancellationToken CancellationToken
        {
            get; init;
        }
    }
}

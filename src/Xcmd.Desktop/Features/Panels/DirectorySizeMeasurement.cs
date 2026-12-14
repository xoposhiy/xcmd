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
        var directory = panel.Session.DirectoryPath;
        using var cancellation = new CancellationTokenSource();
        currentScan = cancellation;
        measuredPanel = panel;
        var calculator = new DirectorySizeCalculator(panel.Session.FileSystem);
        var completed = 0;
        var incomplete = 0;
        var links = 0;
        try
        {
            foreach (var entry in entries)
            {
                showStatus($"Folder sizes: {completed}/{entries.Length} · {entry.Name} · Esc cancels");
                var result = entry.IsLink ? new DirectorySize(0, 0, 1, 0) : await calculator.CalculateAsync(entry.FullPath, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (panel.Session.DirectoryPath != directory)
                    return;
                panel.SetDirectorySize(new(entry.Name, result, DateTimeOffset.UtcNow));
                completed++;
                if (result.Incomplete)
                    incomplete++;
                links += result.SkippedLinks;
            }
            showStatus($"Folder sizes: {completed} calculated · {incomplete} incomplete · {links} links skipped");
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
}

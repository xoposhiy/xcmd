// @implements collect-file-action-dataset
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;
using Microsoft.Diagnostics.Tracing.Session;
using Sminer.Labeling;

namespace Sminer.Collection;

public sealed record FileAccessEvent(int ProcessId, string Path, AccessKind Kind, DateTime Time);

/// <summary>Kernel file I/O and process events from a real-time ETW session.</summary>
public sealed class FileAccessMonitor : IDisposable
{
    private const string SessionName = "sminer-file-actions";

    private readonly TraceEventSession session;
    private readonly Thread pump;
    private readonly string barrierDirectory;
    private readonly Dictionary<string, TaskCompletionSource> barriers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock gate = new();

    public event Action<FileAccessEvent>? FileAccessed;
    public event Action<int, int, string>? ProcessStarted;

    public FileAccessMonitor(string barrierDirectory)
    {
        this.barrierDirectory = barrierDirectory;
        Directory.CreateDirectory(barrierDirectory);

        if (TraceEventSession.GetActiveSessionNames().Contains(SessionName))
            new TraceEventSession(SessionName, TraceEventSessionOptions.Attach).Stop();

        session = new TraceEventSession(SessionName) { StopOnDispose = true, BufferSizeMB = 256 };
        session.EnableKernelProvider(
            KernelTraceEventParser.Keywords.Process
            | KernelTraceEventParser.Keywords.FileIOInit
            | KernelTraceEventParser.Keywords.FileIO
            | KernelTraceEventParser.Keywords.DiskFileIO
            | KernelTraceEventParser.Keywords.VAMap);

        var kernel = session.Source.Kernel;
        kernel.ProcessStart += data => ProcessStarted?.Invoke(data.ProcessID, data.ParentID, data.ImageFileName);
        kernel.ProcessDCStart += data => ProcessStarted?.Invoke(data.ProcessID, data.ParentID, data.ImageFileName);
        kernel.FileIOCreate += data => Report(data.ProcessID, data.FileName, OpenKind(data.CreateDisposition), data.TimeStamp);
        kernel.FileIORead += data => Report(data.ProcessID, data.FileName, AccessKind.Read, data.TimeStamp);
        kernel.FileIOWrite += data => Report(data.ProcessID, data.FileName, AccessKind.Write, data.TimeStamp);
        kernel.FileIODelete += data => Report(data.ProcessID, data.FileName, AccessKind.Delete, data.TimeStamp);
        kernel.FileIORename += data => Report(data.ProcessID, data.FileName, AccessKind.Rename, data.TimeStamp);
        kernel.FileIOMapFile += data => Report(data.ProcessID, data.FileName, AccessKind.Map, data.TimeStamp);

        pump = new Thread(() => session.Source.Process()) { IsBackground = true, Name = "etw" };
        pump.Start();
    }

    public int EventsLost => session.EventsLost;

    private long deliveryWaits;
    private long deliveryWaitTicks;

    public double AverageDeliveryMs =>
        deliveryWaits == 0 ? 0 : TimeSpan.FromTicks(deliveryWaitTicks / deliveryWaits).TotalMilliseconds;

    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Waits until ETW has delivered the events that happened before this call.
    /// The monitor creates a marker file and waits for the event of that file.
    /// ETW keeps one buffer for each processor and hands the buffers of one
    /// flush over in any order, so the first marker can come before older
    /// events of other processors. The monitor then waits for a second marker:
    /// the buffers of the second flush come after all buffers of the first one.
    /// </summary>
    public async Task<bool> WaitForDelivery(TimeSpan timeout)
    {
        var started = DateTime.UtcNow;
        var delivered = await WaitForMarker(started + timeout) && await WaitForMarker(started + timeout);
        Interlocked.Increment(ref deliveryWaits);
        Interlocked.Add(ref deliveryWaitTicks, (DateTime.UtcNow - started).Ticks);
        return delivered;
    }

    private async Task<bool> WaitForMarker(DateTime deadline)
    {
        var marker = Path.Combine(barrierDirectory, $"barrier-{Guid.NewGuid():N}");
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
            barriers[marker] = arrived;
        try
        {
            await File.WriteAllTextAsync(marker, "");
            // ETW hands buffers to a real-time consumer about once per second.
            // Repeated flushes make it hand them over sooner.
            while (!arrived.Task.IsCompleted && DateTime.UtcNow < deadline)
            {
                session.Flush();
                await Task.WhenAny(arrived.Task, Task.Delay(FlushInterval));
            }
            return arrived.Task.IsCompleted;
        }
        finally
        {
            lock (gate)
                barriers.Remove(marker);
            try
            {
                File.Delete(marker);
            }
            catch (IOException) { }
        }
    }

    private void Report(int processId, string? fileName, AccessKind kind, DateTime time)
    {
        if (string.IsNullOrEmpty(fileName))
            return;
        if (kind.HasFlag(AccessKind.Open) && fileName.StartsWith(barrierDirectory, StringComparison.OrdinalIgnoreCase))
        {
            lock (gate)
                if (barriers.TryGetValue(fileName, out var arrived))
                    arrived.TrySetResult();
            return;
        }
        FileAccessed?.Invoke(new FileAccessEvent(processId, fileName, kind, time));
    }

    /// <summary>An open that creates the file or cuts it to zero length replaces the content.</summary>
    private static AccessKind OpenKind(CreateDisposition disposition) => disposition switch
    {
        CreateDisposition.SUPERSEDE or CreateDisposition.CREATE_NEW
            or CreateDisposition.TRUNCATE_EXISTING or CreateDisposition.CREATE_ALWAYS => AccessKind.Open | AccessKind.Replace,
        _ => AccessKind.Open,
    };

    public void Dispose()
    {
        session.Stop();
        pump.Join(TimeSpan.FromSeconds(5));
        session.Dispose();
    }
}

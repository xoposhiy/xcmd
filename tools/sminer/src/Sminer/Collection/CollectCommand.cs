// @implements collect-file-action-dataset
using System.Diagnostics;
using System.Security.Principal;
using Sminer.Dataset;
using Sminer.Hooks;

namespace Sminer.Collection;

/// <summary>The <c>sminer collect</c> command: hooks, ETW, and the labeling loop until Ctrl+C.</summary>
public static class CollectCommand
{
    private static readonly TimeSpan LabelingInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CopyInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StatusInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(30);

    public static int Run(string datasetDirectory)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown executable path.");
        if (!IsElevated())
            return RestartElevated(executable, datasetDirectory);
        try
        {
            return Collect(executable, datasetDirectory);
        }
        catch (Exception exception)
        {
            // The elevated window closes when the process ends, so keep the error on screen.
            Console.Error.WriteLine($"The collector failed: {exception}");
            Console.Error.WriteLine("Press Enter to close this window.");
            Console.ReadLine();
            return 1;
        }
    }

    private static int Collect(string executable, string datasetDirectory)
    {
        var homes = AgentHomes.Current();
        var store = new DatasetStore(datasetDirectory, homes);
        using var session = CreateSession(store, homes);
        var hooks = new HookSettingsFiles(homes.UserHome, executable);
        using var stop = new CancellationTokenSource();
        RegisterShutdown(hooks, stop);
        hooks.InstallAll();
        var status = new Status(session.Collector, session.Monitor, store.CountCalls());
        ShowCollectionStatus(store, status);
        RunCollection(session, store, status, hooks, stop.Token);
        return 0;
    }

    private static CollectionSession CreateSession(DatasetStore store, AgentHomes homes)
    {
        var barrierDirectory = Path.Combine(store.Root, ".barrier");
        var processes = new ProcessTree();
        NativeProcesses.AddAll(processes);
        var monitor = new FileAccessMonitor(barrierDirectory);
        try
        {
            var collector = new Collector(
                processes,
                () => monitor.WaitForDelivery(DeliveryTimeout),
                () => NativeProcesses.AddAll(processes),
                store,
                homes,
                [barrierDirectory + Path.DirectorySeparatorChar]);
            monitor.ProcessStarted += processes.Add;
            monitor.FileAccessed += collector.OnFileAccess;
            return new CollectionSession(monitor, collector);
        }
        catch
        {
            monitor.Dispose();
            throw;
        }
    }

    private static void RegisterShutdown(HookSettingsFiles hooks, CancellationTokenSource stop)
    {
        Console.CancelKeyPress += (_, args) => { args.Cancel = true; stop.Cancel(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => hooks.UninstallAll();
    }

    private static void ShowCollectionStatus(DatasetStore store, Status status)
    {
        Say(store, $"collecting into {store.Root}. Press Ctrl+C to stop.");
        Say(store, "Codex asks to trust new hooks once: run /hooks in Codex.");
        foreach (var line in Legend)
            Console.WriteLine(line);
        Say(store, status.Line());
    }

    private static void RunCollection(CollectionSession session, DatasetStore store, Status status, HookSettingsFiles hooks, CancellationToken stop)
    {
        try
        {
            var server = HookPipe.Serve(session.Collector.OnHook, error => Say(store, $"hook error: {error.Message}"), stop);
            var loop = Loop(session.Collector, store, status, stop);
            Task.WaitAll(server, loop);
        }
        finally
        {
            FinishCollection(session, store, status, hooks);
        }
    }

    private static void FinishCollection(CollectionSession session, DatasetStore store, Status status, HookSettingsFiles hooks)
    {
        hooks.UninstallAll();
        Say(store, "hooks removed, finishing pending calls");
        var deadline = DateTime.Now + ShutdownWait;
        while (session.Collector.PendingCount > 0 && DateTime.Now < deadline)
        {
            session.Collector.LabelReadyCalls();
            Thread.Sleep(LabelingInterval);
        }
        store.CopySessions();
        Say(store, $"stopped. {status.Line()}, average ETW wait in PostToolUse {session.Monitor.AverageDeliveryMs:F0} ms");
    }

    private sealed class CollectionSession(FileAccessMonitor monitor, Collector collector) : IDisposable
    {
        internal FileAccessMonitor Monitor { get; } = monitor;
        internal Collector Collector { get; } = collector;
        public void Dispose() => Monitor.Dispose();
    }

    private static async Task Loop(Collector collector, DatasetStore store, Status status, CancellationToken stop)
    {
        var lastCopy = DateTime.Now;
        var lastStatus = DateTime.Now;
        var shown = status.Line();
        while (!stop.IsCancellationRequested)
        {
            try
            {
                collector.LabelReadyCalls();
                if (DateTime.Now - lastCopy > CopyInterval)
                {
                    store.CopySessions();
                    lastCopy = DateTime.Now;
                }
                if (DateTime.Now - lastStatus > StatusInterval)
                {
                    var line = status.Line();
                    if (line != shown)
                        Say(store, line);
                    shown = line;
                    lastStatus = DateTime.Now;
                }
            }
            catch (Exception exception)
            {
                Say(store, $"labeling error: {exception}");
            }
            try
            {
                await Task.Delay(LabelingInterval, stop);
            }
            catch (OperationCanceledException) { return; }
        }
    }

    private static readonly string[] Legend =
    [
        "The status line shows up every minute when it changes.",
        "Counts are tool calls. In \"calls/files\", files are the labels of those calls; a file in two calls counts twice.",
        "  labeled      calls/files of this run written to the dataset",
        "  dropped      calls of this run not written to the dataset; dropped.jsonl has the reason",
        "  in dataset   calls/files of all runs in the dataset folder",
        "  in progress  calls that started and are not labeled or dropped yet",
        "Warnings show up only when the problem happens:",
        "  late file events  calls labeled before ETW delivered all their file events; labels can miss files",
        "  file events after call end  file events that ETW delivered after their call was labeled; labels miss them",
        "  ETW events lost   file events that ETW lost under load; labels can miss files",
    ];

    /// <summary>The status line: counts for each agent, calls in progress, and warnings.</summary>
    private sealed class Status(Collector collector, FileAccessMonitor monitor, Dictionary<Agent, (int Calls, int Files)> before)
    {
        public string Line()
        {
            var counters = collector.Counters;
            var agents = Enum.GetValues<Agent>().Select(agent =>
                $"{agent}: {counters.Labeled(agent)}/{counters.LabeledFiles(agent)} labeled, {counters.Dropped(agent)} dropped, " +
                $"{before[agent].Calls + counters.Labeled(agent)}/{before[agent].Files + counters.LabeledFiles(agent)} in dataset");
            var line = string.Join(" | ", agents) + $" | {collector.InProgressCount} in progress";

            var warnings = new List<string>();
            if (counters.LateFileEvents > 0)
                warnings.Add($"{counters.LateFileEvents} late file events");
            if (counters.EventsAfterClose > 0)
                warnings.Add($"{counters.EventsAfterClose} file events after call end");
            if (monitor.EventsLost > 0)
                warnings.Add($"{monitor.EventsLost} ETW events lost");
            return warnings.Count == 0 ? line : line + " | warnings: " + string.Join(", ", warnings);
        }
    }

    private static void Say(DatasetStore store, string line)
    {
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} {line}");
        store.Log(line);
    }

    private static bool IsElevated() =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    private static int RestartElevated(string executable, string datasetDirectory)
    {
        Console.WriteLine("ETW needs administrator rights. Starting an elevated collector window.");
        Console.WriteLine($"The dataset goes to {Path.GetFullPath(datasetDirectory)}");
        Process.Start(new ProcessStartInfo(executable, $"collect --dataset \"{Path.GetFullPath(datasetDirectory)}\"")
        {
            UseShellExecute = true,
            Verb = "runas",
        });
        return 0;
    }
}

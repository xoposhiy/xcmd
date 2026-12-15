// @implements collect-file-action-dataset
using System.Text.Json.Nodes;
using Sminer.Dataset;
using Sminer.Hooks;
using Sminer.Labeling;
using Sminer.Transcripts;

namespace Sminer.Collection;

/// <summary>
/// Turns hook events and file accesses into labeled calls.
/// See docs/dataset-collector.md, sections "Collection" and "Candidates".
/// </summary>
public sealed class Collector(
    ProcessTree processes,
    Func<Task<bool>> waitForFileEvents,
    Action refreshProcesses,
    DatasetStore store,
    AgentHomes homes,
    IReadOnlyList<string> ignoredDirectories)
{
    /// <summary>How long a call waits for its result records in the transcript.</summary>
    public static readonly TimeSpan TranscriptTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a call waits for <c>PostToolUse</c>. A denied or interrupted tool
    /// gets no <c>PostToolUse</c>. The wait is long because a tool can wait for
    /// the user approval.
    /// </summary>
    public static readonly TimeSpan PostTimeout = TimeSpan.FromHours(1);

    /// <summary>How long the collector counts the file events that come after the end of a call.</summary>
    private static readonly TimeSpan ClosedCallWatch = TimeSpan.FromSeconds(30);

    private readonly Lock gate = new();
    private readonly Dictionary<CallKey, OpenCall> open = [];
    private readonly List<PendingCall> pending = [];
    private readonly Dictionary<string, TranscriptLines> transcripts = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ClosedCall> closed = [];
    private volatile int watchedCount;

    public CollectorCounters Counters { get; } = new();

    public async Task OnHook(HookMessage message)
    {
        if (message.SessionId is not { } sessionId || message.CallId is not { } callId)
            return;
        var key = new CallKey(message.Agent, sessionId, callId);
        switch (message.Event)
        {
            case "PreToolUse":
                Open(key, message);
                break;
            case "PostToolUse":
                await Close(key, message);
                break;
        }
    }

    public void OnFileAccess(FileAccessEvent access)
    {
        if (watchedCount == 0 || !IsDrivePath(access.Path) || IsIgnored(access.Path) || homes.IsHarnessFile(access.Path))
            return;
        lock (gate)
        {
            var roots = open.Values.Select(call => call.AgentProcessId).Concat(closed.Select(call => call.AgentProcessId)).ToHashSet();
            if (processes.RootOf(access.ProcessId, roots) is not { } root)
                return;
            if (string.Equals(processes.Image(access.ProcessId), "sminer.exe", StringComparison.OrdinalIgnoreCase))
                return;
            var taken = false;
            foreach (var call in open.Values.Where(call => call.Covers(root, access.Time)))
            {
                call.Record(access.Path, access.Kind);
                taken = true;
            }
            if (!taken && closed.Any(call => call.AgentProcessId == root && access.Time >= call.Started && access.Time <= call.Ended))
                Counters.AddEventsAfterClose();
        }
    }

    private void Open(CallKey key, HookMessage pre)
    {
        refreshProcesses();
        if (processes.AgentOf(pre.HookProcessId) is not { } agentProcess)
        {
            Drop(key, pre, "agent process not found");
            return;
        }
        lock (gate)
        {
            open[key] = new OpenCall(pre, agentProcess, DateTime.Now);
            watchedCount = open.Count + closed.Count;
        }
    }

    /// <summary>Existing files that the hook input or output names.</summary>
    private HashSet<string> Mentions(HookMessage post, Dictionary<string, AccessKind> accesses)
    {
        var hookText = JsonStrings.Text(post.Payload["tool_input"], post.Payload["tool_response"]);
        var mentions = new HashSet<string>(
            PathMentions.Find(hookText, post.WorkingDirectory, homes.UserHome, File.Exists), StringComparer.OrdinalIgnoreCase);
        mentions.UnionWith(PathMentions.FindAccessed(hookText, accesses.Select(access => (access.Key, access.Value))).Where(File.Exists));
        return mentions;
    }

    private async Task Close(CallKey key, HookMessage post)
    {
        OpenCall? call;
        lock (gate)
        {
            if (!open.TryGetValue(key, out call))
            {
                Drop(key, post, "no PreToolUse");
                return;
            }
            call.Ended = DateTime.Now;
        }

        if (!await waitForFileEvents())
            Counters.AddLateFileEvents();

        Dictionary<string, AccessKind> accesses;
        lock (gate)
        {
            open.Remove(key);
            closed.Add(new ClosedCall(call.AgentProcessId, call.Started, call.Ended.Value));
            watchedCount = open.Count + closed.Count;
            accesses = new(call.Accesses, StringComparer.OrdinalIgnoreCase);
        }

        var mentions = Mentions(post, accesses);
        AtomicSaves.Mark(accesses, mentions, call.Started);
        var snapshot = Snapshots.Take(SnapshotOrder(accesses, mentions));

        lock (gate)
            pending.Add(new PendingCall(key, call.Pre, post, call.Started, call.Ended!.Value, accesses, mentions, snapshot));
    }

    /// <summary>Mentioned files first, then written, then read, then the rest.</summary>
    private static IEnumerable<string> SnapshotOrder(Dictionary<string, AccessKind> accesses, IReadOnlySet<string> mentions) =>
        mentions
            .Concat(accesses.Where(a => a.Value.HasFlag(AccessKind.Write)).Select(a => a.Key))
            .Concat(accesses.Where(a => (a.Value & (AccessKind.Read | AccessKind.Map)) != 0).Select(a => a.Key))
            .Concat(accesses.Keys);

    /// <summary>Labels the pending calls whose results reached the transcript. Drops the calls that waited too long.</summary>
    public void LabelReadyCalls()
    {
        DropCallsWithoutPost(DateTime.Now);

        List<PendingCall> waiting;
        lock (gate)
            waiting = [.. pending];

        foreach (var call in waiting)
        {
            var files = homes.TranscriptFiles(call.Key.Agent, call.Post.TranscriptPath ?? call.Pre.TranscriptPath, call.Key.SessionId);
            var found = files
                .Select(file => (File: file, Text: TranscriptCalls.Find(Lines(file), call.Key.CallId)))
                .FirstOrDefault(match => match.Text is not null);

            if (found.Text is not null)
            {
                Complete(call, found.File, found.Text, files);
                lock (gate)
                    pending.Remove(call);
            }
            else if (DateTime.Now - call.Ended > TranscriptTimeout)
            {
                Drop(call.Key, call.Post, files.Count == 0 ? "transcript not found" : "no result in transcript");
                lock (gate)
                    pending.Remove(call);
            }
        }
        lock (gate)
            foreach (var stale in transcripts.Keys.Where(file => pending.All(call => !call.MayUse(file))).ToList())
                transcripts.Remove(stale);
    }

    /// <summary>Drops the open calls that did not get <c>PostToolUse</c> in time and stops watching old closed calls.</summary>
    public void DropCallsWithoutPost(DateTime now)
    {
        lock (gate)
        {
            foreach (var (key, call) in open.Where(entry => entry.Value.Ended is null && now - entry.Value.Started > PostTimeout).ToList())
            {
                open.Remove(key);
                Drop(key, call.Pre, "no PostToolUse");
            }
            closed.RemoveAll(old => now - old.Ended > ClosedCallWatch);
            watchedCount = open.Count + closed.Count;
        }
    }

    public int PendingCount
    {
        get
        {
            lock (gate)
                return pending.Count;
        }
    }

    /// <summary>Calls that started and are not labeled or dropped yet.</summary>
    public int InProgressCount
    {
        get
        {
            lock (gate)
                return open.Count + pending.Count;
        }
    }

    private void Complete(PendingCall call, string transcript, CallText text, IReadOnlyList<string> sessionFiles)
    {
        var mentioned = new HashSet<string>(call.MentionsAtPost, StringComparer.OrdinalIgnoreCase);
        mentioned.UnionWith(PathMentions.Find(
            text.Input + "\n" + text.Output, call.Post.WorkingDirectory, homes.UserHome,
            path => call.Snapshot.ContainsKey(path) || File.Exists(path)));

        var candidates = call.Snapshot
            .Select(file => new Candidate(file.Key, call.Accesses.GetValueOrDefault(file.Key), mentioned.Contains(file.Key), file.Value))
            .Concat(mentioned.Where(path => !call.Snapshot.ContainsKey(path)).Select(path => new Candidate(path, AccessKind.None, true, null)))
            .Where(candidate => !IsIgnored(candidate.Path));

        var (labels, relevant) = CallLabeler.Run(text, candidates);
        store.AppendCall(new JsonObject
        {
            ["agent"] = call.Key.Agent.ToString(),
            ["sessionId"] = call.Key.SessionId,
            ["callId"] = call.Key.CallId,
            ["tool"] = call.Post.ToolName,
            ["cwd"] = call.Post.WorkingDirectory,
            ["transcript"] = store.CopyPath(call.Key.Agent, transcript),
            ["started"] = call.Started.ToString("O"),
            ["ended"] = call.Ended.ToString("O"),
            ["accessedFiles"] = call.Accesses.Count,
            ["labels"] = CallRecords.WithGitStates(CallRecords.Labels(labels), GitStatus.Classify),
            ["candidates"] = CallRecords.Candidates(relevant, store.SaveSnapshot),
        });
        store.MarkSessionFiles(call.Key.Agent, sessionFiles);
        Counters.AddLabeled(call.Key.Agent, labels.Select(label => label.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private void Drop(CallKey key, HookMessage message, string reason)
    {
        Counters.AddDropped(key.Agent);
        store.AppendDropped(new JsonObject
        {
            ["time"] = DateTime.Now.ToString("O"),
            ["agent"] = key.Agent.ToString(),
            ["sessionId"] = key.SessionId,
            ["callId"] = key.CallId,
            ["tool"] = message.ToolName,
            ["reason"] = reason,
        });
    }

    private IEnumerable<string> Lines(string file)
    {
        lock (gate)
        {
            if (!transcripts.TryGetValue(file, out var cached))
                transcripts[file] = cached = new TranscriptLines(file);
            return cached.Current();
        }
    }

    private bool IsIgnored(string path) =>
        ignoredDirectories.Any(directory => path.StartsWith(directory, StringComparison.OrdinalIgnoreCase));

    private static bool IsDrivePath(string path) =>
        path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';

    /// <summary>A labeled call. Its file events that ETW delivers later are counted, not used.</summary>
    private sealed record ClosedCall(int AgentProcessId, DateTime Started, DateTime Ended);

    private sealed record CallKey(Agent Agent, string SessionId, string CallId);

    private sealed class OpenCall(HookMessage pre, int agentProcessId, DateTime started)
    {
        public HookMessage Pre { get; } = pre;
        public int AgentProcessId { get; } = agentProcessId;
        public DateTime Started { get; } = started;
        public DateTime? Ended
        {
            get; set;
        }
        public Dictionary<string, AccessKind> Accesses { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool Covers(int agentProcessId, DateTime time) =>
            AgentProcessId == agentProcessId && time >= Started && !(Ended is { } ended && time > ended);

        public void Record(string path, AccessKind kind)
        {
            var known = Accesses.GetValueOrDefault(path);
            if (kind.HasFlag(AccessKind.Read) && !known.HasFlag(AccessKind.Write))
                kind |= AccessKind.ReadBeforeWrite;
            Accesses[path] = known | kind;
        }
    }

    private sealed record PendingCall(
        CallKey Key,
        HookMessage Pre,
        HookMessage Post,
        DateTime Started,
        DateTime Ended,
        Dictionary<string, AccessKind> Accesses,
        IReadOnlySet<string> MentionsAtPost,
        Dictionary<string, string?> Snapshot)
    {
        public bool MayUse(string transcript) =>
            string.Equals(Post.TranscriptPath ?? Pre.TranscriptPath, transcript, StringComparison.OrdinalIgnoreCase)
            || transcript.Contains(Key.SessionId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Transcript lines, read again only when the file grows.</summary>
    private sealed class TranscriptLines(string path)
    {
        private long length = -1;
        private string[] lines = [];

        public string[] Current()
        {
            try
            {
                var size = new FileInfo(path).Length;
                if (size == length)
                    return lines;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                lines = reader.ReadToEnd().Split('\n');
                length = size;
            }
            catch (IOException) { }
            return lines;
        }
    }
}

/// <summary>Counts of one collector run.</summary>
public sealed class CollectorCounters
{
    private readonly int[] labeled = new int[Enum.GetValues<Agent>().Length];
    private readonly int[] labeledFiles = new int[Enum.GetValues<Agent>().Length];
    private readonly int[] dropped = new int[Enum.GetValues<Agent>().Length];
    private int lateFileEvents;
    private int eventsAfterClose;

    public int Labeled(Agent agent) => Volatile.Read(ref labeled[(int)agent]);

    /// <summary>Files with a label in the labeled calls. A file in two calls counts twice.</summary>
    public int LabeledFiles(Agent agent) => Volatile.Read(ref labeledFiles[(int)agent]);
    public int Dropped(Agent agent) => Volatile.Read(ref dropped[(int)agent]);

    /// <summary>Calls closed before ETW confirmed the delivery of their file events.</summary>
    public int LateFileEvents => Volatile.Read(ref lateFileEvents);

    public void AddLabeled(Agent agent, int files)
    {
        Interlocked.Increment(ref labeled[(int)agent]);
        Interlocked.Add(ref labeledFiles[(int)agent], files);
    }
    public void AddDropped(Agent agent) => Interlocked.Increment(ref dropped[(int)agent]);
    public void AddLateFileEvents() => Interlocked.Increment(ref lateFileEvents);

    /// <summary>File events of a call that ETW delivered after the call was closed. Labels miss them.</summary>
    public int EventsAfterClose => Volatile.Read(ref eventsAfterClose);
    public void AddEventsAfterClose() => Interlocked.Increment(ref eventsAfterClose);
}

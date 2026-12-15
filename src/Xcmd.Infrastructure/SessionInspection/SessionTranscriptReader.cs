// @implements agent-session-overview, open-viewers, view-recent-agent-sessions
using System.Text.Json;
using Xcmd.Core.Sessions;
using Xcmd.Infrastructure.Archives;
using Xcmd.Infrastructure.SessionInspection.Codex;
using Xcmd.Infrastructure.SessionInspection.Json;
using Xcmd.Infrastructure.SessionInspection.Trace;

namespace Xcmd.Infrastructure.SessionInspection;

public sealed class SessionTranscriptReader(string codexHome, string claudeHome)
{
    public static SessionTranscriptReader Local() => new(Home("CODEX_HOME", ".codex"), Home("CLAUDE_CONFIG_DIR", ".claude"));

    private static string Home(string variable, string fallback) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } dir ? dir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), fallback);

    public Task<SessionActivityReport> ReadActivityAsync(AgentSession session, CancellationToken token) => Task.Run(() =>
    {
        var records = ReadRecords(session, token);
        ActivityFileEvidence.Apply(records, token);
        return new SessionActivityReport(records.Finish(session), token);
    }, token);

    private TraceRecords ReadRecords(AgentSession session, CancellationToken token)
    {
        var trace = new TraceRecords(session.ProjectDirectory);
        if (session.Agent == SessionAgent.ClaudeCode)
            ReadClaude(session, trace, token);
        else
            ReadCodex(session, trace, token);
        return trace;
    }

    private void ReadCodex(AgentSession session, TraceRecords trace, CancellationToken token)
    {
        var queue = new Queue<(Guid Id, string Name)>();
        var seen = new HashSet<Guid> { session.Id };
        var names = new HashSet<string> { SessionTrace.MainAgent };
        queue.Enqueue((session.Id, SessionTrace.MainAgent));
        while (queue.TryDequeue(out var next))
        {
            token.ThrowIfCancellationRequested();
            ReadCodexAgent(session, trace, next, token);
            foreach (var child in trace.Children.Where(child => seen.Add(child.Key)))
                queue.Enqueue((child.Key, names.Add(child.Value) ? child.Value : child.Value + " · " + child.Key.ToString("N")[^8..]));
        }
    }

    private void ReadCodexAgent(AgentSession session, TraceRecords trace, (Guid Id, string Name) agent, CancellationToken token)
    {
        var main = agent.Id == session.Id;
        var path = (main ? ExistingTranscript(session.TranscriptPath) : null) ?? FindCodex(agent.Id, token);
        if (path == null)
        {
            if (main)
                throw Missing();
            trace.MissingAgents++;
            return;
        }
        var parser = new CodexTraceReader(trace, agent.Name, agent.Id, main ? session.Directory : "", trace.ForAgent(agent.Name, agent.Id.ToString("D")));
        if (main)
            ReadLines(path, trace, parser.Record, token);
        else
            ReadRelated(trace, () => ReadLines(path, trace, parser.Record, token));
        parser.Finish();
    }

    private string? FindCodex(Guid id, CancellationToken token)
    {
        foreach (var folder in new[] { "sessions", "archived_sessions" })
        {
            var root = Path.Combine(codexHome, folder);
            if (!Directory.Exists(root))
                continue;
            foreach (var dir in Directories(root))
            {
                token.ThrowIfCancellationRequested();
                var file = Directory.EnumerateFiles(dir, "*" + id.ToString("D") + ".jsonl*")
                    .FirstOrDefault(f => f.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jsonl.zst", StringComparison.OrdinalIgnoreCase));
                if (file != null)
                    return file;
            }
        }
        return null;
    }

    private static string? ExistingTranscript(string? path) => File.Exists(path) ? path :
        path != null && File.Exists(path + ".zst") ? path + ".zst" : null;

    private static IEnumerable<string> Directories(string root) =>
        Directory.EnumerateDirectories(root, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).Prepend(root);

    private void ReadClaude(AgentSession session, TraceRecords trace, CancellationToken token)
    {
        var path = ClaudeTranscript(session) ?? throw Missing();
        Parse(path, SessionTrace.MainAgent);
        var children = Path.Combine(Path.GetDirectoryName(path)!, session.Id.ToString("D"), "subagents");
        if (!Directory.Exists(children))
            return;
        foreach (var sub in Directory.EnumerateFiles(children, "agent-*.jsonl").Order(StringComparer.OrdinalIgnoreCase))
        {
            var subagent = ClaudeSubagent.Read(sub);
            if (subagent.ForkCall != null)
                trace.ForkedAgents.Add(subagent.Label);
            ReadRelated(trace, () => Parse(sub, subagent.Label, subagent.ForkCall));
        }

        void Parse(string file, string agent, string? forkCall = null)
        {
            var parser = new ClaudeTraceReader(trace, agent, agent == SessionTrace.MainAgent ? session.Directory : "", trace.ForAgent(agent, Path.GetFileNameWithoutExtension(file)), forkCall);
            ReadLines(file, trace, parser.Record, token);
            parser.Finish();
        }
    }

    private string? ClaudeTranscript(AgentSession session)
    {
        var path = ExistingTranscript(session.TranscriptPath);
        var root = Path.Combine(claudeHome, "projects");
        if (path == null && Directory.Exists(root))
            path = Directory.EnumerateDirectories(root).Select(dir => Path.Combine(dir, session.Id.ToString("D") + ".jsonl")).FirstOrDefault(File.Exists);
        return path;
    }

    // A Claude subagent transcript can have a metadata file with the agent type and the tool call that forked it.
    private sealed record ClaudeSubagent(string Label, string? ForkCall)
    {
        public static ClaudeSubagent Read(string transcript)
        {
            var id = Path.GetFileNameWithoutExtension(transcript)["agent-".Length..];
            var meta = Path.ChangeExtension(transcript, ".meta.json");
            if (!File.Exists(meta))
                return new("Agent " + id, null);
            var details = TraceJson.Object(File.ReadAllText(meta));
            var label = details.Str("agentType") is { Length: > 0 } type ? type + " · " + id : "Agent " + id;
            var forkCall = details.Field("isFork").ValueKind == JsonValueKind.True && details.Str("toolUseId") is { Length: > 0 } call ? call : null;
            return new(label, forkCall);
        }
    }

    private static FileNotFoundException Missing() => new("This session has no transcript in the local agent history. It may have been moved or saved on another device.");

    private static void ReadRelated(TraceRecords trace, Action read)
    {
        try
        {
            read();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { trace.MissingAgents++; }
    }

    private static void ReadLines(string path, TraceRecords trace, Action<JsonElement, long, int> record, CancellationToken token)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
        using var data = path.EndsWith(".zst", StringComparison.OrdinalIgnoreCase) ? ArchiveCompression.Open(stream, SharpCompress.Common.CompressionType.ZStandard) : stream;
        using var reader = new StreamReader(data);
        int number = 0;
        while (reader.ReadLine() is { } line)
        {
            number++;
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line))
                continue;
            try
            {
                using var json = JsonDocument.Parse(line);
                var root = json.RootElement;
                if (root.Field("timestamp") is { ValueKind: JsonValueKind.String } time && time.TryGetDateTimeOffset(out var at))
                    record(root, at.ToUnixTimeMilliseconds(), number);
            }
            catch (JsonException) { trace.Skipped++; }
        }
    }
}

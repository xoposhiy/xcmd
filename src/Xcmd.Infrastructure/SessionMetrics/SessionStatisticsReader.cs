// @implements view-recent-agent-sessions
using System.Text.Json;
using Xcmd.Core.Sessions;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionMetrics;

public static class SessionStatisticsReader
{
    public static Task<SessionStatistics?> ReadAsync(AgentSession session, CancellationToken token) =>
        Task.Run(() => Read(session, token), token);

    private static SessionStatistics? Read(AgentSession session, CancellationToken token)
    {
        var path = TranscriptPath(session);
        if (path == null)
            return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
        using var reader = new StreamReader(stream);
        TranscriptStatistics stats = session.Agent == SessionAgent.Codex ? new CodexStatistics(session.Id) : new ClaudeStatistics();
        return ReadRecords(reader, stats, token);
    }

    private static string? TranscriptPath(AgentSession session)
    {
        if (session.TranscriptPath != null || session.Agent != SessionAgent.ClaudeCode)
            return session.TranscriptPath;
        var home = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var projects = Path.Combine(home, "projects");
        return Directory.Exists(projects)
            ? Directory.EnumerateDirectories(projects).Select(dir => Path.Combine(dir, session.Id + ".jsonl")).FirstOrDefault(File.Exists)
            : null;
    }

    private static SessionStatistics? ReadRecords(StreamReader reader, TranscriptStatistics stats, CancellationToken token)
    {
        var hasRecords = false;
        while (reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement.Field("type").ValueKind != JsonValueKind.String)
                    continue;
                hasRecords = true;
                stats.Record(doc.RootElement);
            }
            catch (JsonException) { /* A live transcript may end with an incomplete record. */ }
        }
        return hasRecords ? stats.Result() : null;
    }
}

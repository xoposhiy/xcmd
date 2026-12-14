// @implements agent-session-overview, agent-session-turns-spending, agent-session-file-spending
namespace Xcmd.Core.Sessions;

public sealed record SessionActivityRow(string Key, string Number, string Caption, SessionDialogue? Message,
    IReadOnlyList<SessionResponseActivity> Responses, SessionActionCounts Counts)
{
    public IReadOnlyList<SessionActivityRow> Children { get; init; } = [];
    public long? Waiting
    {
        get; init;
    }
    public long? ActiveUntil
    {
        get; init;
    }
}

public sealed record SessionActivityReference(string Name, IReadOnlyList<SessionResponseActivity> Responses);

public sealed class SessionActivityReport
{
    public const long WaitingThreshold = 20 * 60 * 1000;
    public SessionTrace Trace
    {
        get;
    }
    public IReadOnlyList<SessionActivityRow> Timeline
    {
        get;
    }
    public IReadOnlyList<SessionResponseActivity> Responses
    {
        get;
    }
    public IReadOnlyDictionary<string, IReadOnlyList<SessionActivityRow>> AgentRows
    {
        get;
    }
    public IReadOnlyList<SessionActivityReference> Skills
    {
        get;
    }
    public IReadOnlyList<SessionActivityReference> Servers
    {
        get;
    }
    public SessionActivityMetrics Totals
    {
        get;
    }
    public IReadOnlyDictionary<TraceCall, SessionToolResultContext> ToolResults
    {
        get;
    }
    public IReadOnlyDictionary<TraceCall, SessionContextByAction> CallContext
    {
        get;
    }

    public SessionActivityReport(SessionTrace trace, CancellationToken token = default)
    {
        Trace = trace;
        var timeline = new SessionActivityTimeline(trace, token);
        Timeline = timeline.Main;
        AgentRows = timeline.Agents;
        Responses = timeline.Responses;
        ToolResults = timeline.ToolResults;
        CallContext = timeline.CallContext;
        Totals = SessionActivityMetrics.For(Responses);
        Skills = References(SkillNames);
        Servers = References(McpServers);
    }

    public SessionActivityMetrics Measure(IEnumerable<SessionResponseActivity> responses) => SessionActivityMetrics.For(responses);

    public SessionActivityMetrics MeasureOwnRow(SessionActivityRow row) =>
        Measure(row.Responses.Where(entry => entry.Agent == row.Message?.Agent));

    public long ActiveTime(IReadOnlyCollection<SessionActivityRow> rows)
    {
        var intervals = rows.SelectMany(row => row.Responses).Where(entry => entry.HasActivity)
            .Distinct().Select(entry => (entry.Start, entry.End)).ToList();
        foreach (var row in rows.Where(row => row.Message != null && row.ActiveUntil.HasValue))
            intervals.Add((row.Message!.At, row.ActiveUntil!.Value));

        long total = 0, end = Trace.Start;
        foreach (var (start, stop) in intervals.OrderBy(interval => interval.Start))
        {
            total += Math.Max(0, stop - Math.Max(start, end));
            end = Math.Max(end, stop);
        }
        return total;
    }

    private SessionActivityReference[] References(Func<TraceCall, IEnumerable<string>> names) => Responses
        .SelectMany(entry => entry.Calls.SelectMany(names).Distinct(StringComparer.OrdinalIgnoreCase).Select(name => (name, entry)))
        .GroupBy(pair => pair.name, StringComparer.OrdinalIgnoreCase)
        .Select(group => new SessionActivityReference(group.Key, group.Select(pair => pair.entry).ToArray())).ToArray();

    private static IEnumerable<string> SkillNames(TraceCall call)
    {
        foreach (var file in call.Files.Where(file => file.Action == "Read"))
        {
            var parts = file.Path.Split('/');
            if (parts.Length >= 2 && parts[^1].Equals("SKILL.md", StringComparison.OrdinalIgnoreCase))
                yield return parts[^2];
        }
        if (call.InvokedSkill is { Length: > 0 } name)
            yield return name;
    }

    private static IEnumerable<string> McpServers(TraceCall call)
    {
        if (call.McpServer is { Length: > 0 } server)
        {
            yield return server;
            yield break;
        }
        if (call.ToolName?.Split("__", StringSplitOptions.None) is ["mcp", { Length: > 0 } name, { Length: > 0 }, ..])
            yield return name;
    }
}

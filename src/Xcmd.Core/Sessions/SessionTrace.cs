// @implements agent-session-overview, open-viewers, agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;

namespace Xcmd.Core.Sessions;

public sealed record TraceFile(string Path, string Action, int FirstLine = 0, int Lines = 0, int TotalLines = 0)
{
    public FileAction? RecognizedAction
    {
        get; init;
    }
    public string DisplayAction => RecognizedAction switch
    {
        FileAction.ReadFull => "Read full",
        FileAction.ReadPart => "Read part",
        FileAction.WriteFull => "Write full",
        FileAction.WritePart => "Write part",
        _ => Action.Length > 0 ? Action : "Path only"
    };
}
public sealed record TraceCall(string Agent, string Title, long Start, long End,
    IReadOnlyList<TraceFile> Files, bool Failed = false, string? Evidence = null)
{
    public int Id
    {
        get; init;
    }
    public string? Input
    {
        get; init;
    }
    public string? Output
    {
        get; init;
    }
    public string? JavaScript
    {
        get; init;
    }
    public string? Command
    {
        get; init;
    }
    public string? ToolName
    {
        get; init;
    }
    public string? RecordType
    {
        get; init;
    }
    public string? Shell
    {
        get; init;
    }
    public string? McpServer
    {
        get; init;
    }
    public IReadOnlyList<string> LinkedAgents { get; init; } = [];
    public ToolInput? FileInput
    {
        get; init;
    }
    public ToolResult? FileResult
    {
        get; init;
    }
    public bool HasMedia
    {
        get; init;
    }
    public string? InvokedSkill
    {
        get; init;
    }
    public string? WorkingDirectory
    {
        get; init;
    }
    public ResponseKey? Response
    {
        get; init;
    }
    public int EmissionOrder
    {
        get; init;
    }
    public (long At, int Order)? DeliveredResult
    {
        get; init;
    }
    public bool Completed { get; init; } = true;
    public bool IsStandaloneJavaScript => JavaScript != null && JavaScript == Input;
}
public sealed record SessionDialogue(string Agent, string Text, bool IsUser, long At, int Order);
/// <summary>A point after which the agent sends a new, shorter history, for example after compaction.</summary>
public readonly record struct SessionContextReset(string Agent, long At, int Order);

public sealed class SessionTrace
{
    public const string MainAgent = "Main agent";
    public long Start
    {
        get;
    }
    public long End
    {
        get;
    }
    public IReadOnlyList<TraceCall> Calls
    {
        get;
    }
    public IReadOnlyList<string> Agents
    {
        get;
    }
    public string? Note
    {
        get; init;
    }
    public string? Model
    {
        get; init;
    }
    public IReadOnlyList<SessionDialogue> Dialogue { get; init; } = [];
    public IReadOnlyDictionary<string, string> AgentStreams { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<SessionContextReset> ContextResets { get; init; } = [];
    /// <summary>Agents whose first request includes the parent's history up to the spawning call.</summary>
    public IReadOnlySet<string> ForkedAgents { get; init; } = new HashSet<string>();
    private readonly bool caseSensitivePaths;
    public string FileKey(string path)
    {
        var unix = path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal);
        var windows = path.StartsWith("//", StringComparison.Ordinal) || path.Length > 1 && path[1] == ':';
        return unix || caseSensitivePaths && !windows ? path : path.ToUpperInvariant();
    }
    public IReadOnlyList<SessionResponse> Responses
    {
        get;
    }
    public decimal TotalCost => Responses.Sum(response => response.Cost.Usd ?? 0);
    private readonly IReadOnlyDictionary<ResponseKey, SessionResponse> responsesByKey;
    public SessionResponse? ResponseFor(TraceCall call) => call.Response is { } key ? responsesByKey.GetValueOrDefault(key) : null;

    public SessionTrace(long start, long end, IEnumerable<TraceCall> calls, bool caseSensitivePaths = false,
        IEnumerable<ResponseRecord>? responses = null)
    {
        Start = start;
        End = Math.Max(start, end);
        this.caseSensitivePaths = caseSensitivePaths;
        var allCalls = calls.Select((call, index) => call.Response == null
            ? call with
            {
                Response = new("", index.ToString(System.Globalization.CultureInfo.InvariantCulture))
            } : call)
            .OrderBy(call => call.End).ToArray();
        Calls = allCalls.Where(call => call.Completed).ToArray();
        var byResponse = allCalls.ToLookup(call => call.Response!.Value);
        var recorded = (responses ?? []).ToDictionary(response => response.Key);
        foreach (var group in byResponse)
        {
            var first = group.MinBy(call => call.Start)!;
            recorded.TryAdd(group.Key, new(group.Key, first.Agent, first.Start, null, ResponseCost.Missing())
            {
                IsRecorded = false,
                EmissionOrder = first.EmissionOrder
            });
        }
        Responses = recorded.Values.OrderBy(response => response.At).Select((response, index) =>
            new SessionResponse(index, response, byResponse[response.Key].OrderBy(call => call.EmissionOrder).ThenBy(call => call.Start).ToArray()))
            .ToArray();
        responsesByKey = Responses.ToDictionary(response => response.Record.Key);
        Agents = Calls.Select(call => call.Agent).Concat(Responses.Select(response => response.Agent)).Prepend(MainAgent).Distinct().ToArray();
    }
}

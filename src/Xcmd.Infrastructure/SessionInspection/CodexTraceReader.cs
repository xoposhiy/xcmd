// @implements inspect-agent-session
using System.Text.Json;
using Xcmd.Core;

namespace Xcmd.Infrastructure;

internal sealed class CodexTraceReader(TraceRecords trace, string agent, Guid thread, string directory, ClassificationEvidence evidence)
{
    private readonly Dictionary<string, PendingTool> pending = [];
    private readonly List<(string Id, TraceCall Call)> structured = [];
    private readonly HashSet<string> runtimeIds = [];
    private readonly List<(string Id, string Tool, TraceCall Call)> raw = [];
    private readonly List<TraceMarker> messages = [];
    private readonly List<TraceMarker> userEvents = [];
    private readonly List<TraceMarker> legacyMessages = [];
    private readonly Dictionary<int, string> scripts = [];
    private readonly List<(long Start, long End, int Order, ResponseKey? Key)> envelopes = [];
    private readonly CodexResponses responses = new(trace, agent, thread);
    private readonly CodexDialogue dialogue = new(trace, agent);
    private string cwd = directory;
    private int copiedHistoryEnd;
    private readonly Dictionary<string, string> spawnedThreads = [];

    internal void Record(JsonElement record, long at, int line)
    {
        evidence.Line = line;
        var p = record.Field("payload");
        if (!IsOwn(record, p, line)) return;
        trace.Observe(at);
        switch (record.Str("type"))
        {
            case "compacted":
                trace.ContextResets.Add(new(agent, at, line));
                break;
            case "session_meta":
            case "turn_context":
                responses.Context(p);
                if (agent == SessionTrace.MainAgent && p.Str("model") is { Length: > 0 } model) trace.Model = model;
                if (p.Str("cwd") is { Length: > 0 } location) cwd = location;
                break;
            case "token_usage_record":
                responses.Usage(p, at, line);
                break;
            case "event_msg" when p.Str("type") == "token_count":
                responses.LegacyUsage(p.Field("info"), at, line);
                break;
            case "event_msg" when p.Str("type") is "task_started" or "task_complete" or "turn_aborted":
                responses.Boundary(at, line);
                break;
            case "response_item":
                Response(p, at);
                break;
            case "event_msg" when p.Str("type") == "item_completed":
                Item(p, at);
                break;
            case "event_msg" when p.Str("type") == "user_message":
                responses.Boundary(at, line);
                userEvents.Add(new(p.Str("message"), at));
                evidence.Message("UserMessage", p.Str("message"));
                dialogue.Add(p.Str("message"), true, at, line, DialogueSource.Event);
                break;
            case "event_msg" when p.Str("type") == "agent_message" && p.Str("phase") != "analysis":
                dialogue.Add(p.Str("message"), false, at, line, DialogueSource.Event);
                break;
        }
    }

    // A spawned agent's file repeats records from the parent's file; the parent reader already reads them.
    private bool IsOwn(JsonElement record, JsonElement payload, int line)
    {
        if (Guid.TryParse(payload.Str("thread_id"), out var owner) && owner != thread) return false;
        if (line > 1) return line > copiedHistoryEnd;
        if (record.Str("type") != "session_meta") return true;
        // The ordinal is the zero-based line of the agent's own first record.
        if (ResponseUsageReader.Count(payload, "subagent_history_start_ordinal") is { } start) copiedHistoryEnd = (int)Math.Min(start, int.MaxValue);
        if (payload.Str("forked_from_id").Length > 0) trace.ForkedAgents.Add(agent);
        return true;
    }

    private void Response(JsonElement p, long at)
    {
        var id = p.Str("call_id");
        switch (p.Str("type"))
        {
            case "function_call":
            case "custom_tool_call":
                var input = p.Str("arguments") is { Length: > 0 } args ? args : p.Str("input");
                var script = p.Str("type") == "custom_tool_call" && p.Str("name") is "exec" or "functions.exec" ? input : null;
                pending[id] = new(p.Str("name"), input, at, cwd)
                {
                    Response = responses.Output(at, evidence.Line, call: id),
                    Order = evidence.Line,
                    JavaScript = script,
                    RecordType = p.Str("type") == "custom_tool_call" ? "Custom tool call" : "Function call",
                    Shell = TraceJson.Object(input).Str("shell")
                };
                if (script != null) scripts[evidence.Line] = script;
                if (p.Str("name").EndsWith("update_plan", StringComparison.Ordinal))
                    trace.MarkStep(agent, TraceJson.Object(input).Field("plan"), at);
                break;
            case "function_call_output":
            case "custom_tool_call_output":
                if (pending.Remove(id, out var tool))
                {
                    responses.ToolReturned(tool.Response);
                    if (tool.Name.Split('.').Last() is "exec" or "wait" or "exec_command" or "apply_patch")
                        envelopes.Add((tool.Start, at, tool.Order, tool.Response));
                    Result(id, tool, p.Field("output").Words(), at);
                }
                break;
            case "message" when p.Str("role") == "user":
                responses.Boundary(at, evidence.Line);
                legacyMessages.Add(new(p.Field("content").Words(), at));
                evidence.Message("UserMessage", p.Field("content").Words());
                dialogue.Add(p.Field("content").Words(), true, at, evidence.Line, DialogueSource.Response);
                break;
            case "message" when p.Str("role") == "assistant":
                var title = p.Field("content").Words();
                responses.Output(at, evidence.Line, title);
                if (p.Str("phase") != "analysis") dialogue.Add(title, false, at, evidence.Line, DialogueSource.Response);
                evidence.Message("AgentMessage", p.Field("content").Words());
                if (p.Str("phase") == "commentary") trace.MarkProgress(agent, p.Field("content").Words(), at);
                break;
            case "reasoning":
                responses.Output(at, evidence.Line);
                break;
        }
    }

    private void Result(string id, PendingTool tool, string output, long at)
    {
        var toolName = tool.Name.Split('.').Last();
        var args = TraceJson.Object(tool.Input);
        var command = args.Str("cmd") is { Length: > 0 } cmd ? cmd : args.Str("command");
        var location = args.Str("workdir") is { Length: > 0 } dir ? dir : tool.Directory;
        var envelope = TraceJson.Object(output);
        var (captured, exit) = CodexCommandResult.Read(output, envelope);
        var shell = args.Str("shell") is { Length: > 0 } explicitShell ? explicitShell : location.StartsWith('/') ? "sh" : "pwsh";
        TraceFile[] files = !trace.FileCoverageStudy ? [] : toolName switch
        {
            "apply_patch" when exit == 0 || envelope.ValueKind == JsonValueKind.Undefined =>
                ToolEvidence.PatchResult(tool.Input, captured.Length > 0 ? captured : output, location, trace.Project),
            "exec_command" or "shell_command" when exit == 0 => ShellReadEvidence.Read(shell, command, captured, location, trace.Project),
            _ => []
        };
        var spawnedId = "";
        if (tool.Name.EndsWith("spawn_agent", StringComparison.Ordinal))
        {
            spawnedId = TraceJson.Object(output).Str("agent_id") is { Length: > 0 } agentId ? agentId : spawnedThreads.GetValueOrDefault(id, "");
            Child(spawnedId, args.Str("task_name"));
        }
        var failed = exit is not (null or 0) || output.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith("apply_patch verification failed", StringComparison.OrdinalIgnoreCase);
        var outcome = failed ? "failed" : exit == 0 ? "exit 0" : "exit unknown";
        var review = !trace.FileCoverageStudy ? null : toolName is "exec_command" or "shell_command" ? CoverageRouting.Shell(shell, command, captured, outcome, location, trace.Project, files)
            : CoverageRouting.Other(tool.Name, tool.Input, output, outcome, location, trace.Project);
        var line = evidence.Line;
        var details = envelope.ValueKind == JsonValueKind.Object && envelope.Field("output").ValueKind == JsonValueKind.Undefined ? envelope : default;
        evidence.Result(line, tool with { Directory = location }, command, new(captured, outcome, failed, exit, details), id);
        var call = TraceRecords.Call(agent, tool with { Directory = location }, at, command, output, files, failed);
        raw.Add((id, toolName, call with { Review = review, Id = line, LinkedAgents = spawnedId.Length > 0 ? [spawnedId] : [] }));
    }

    private void Child(string id, string name)
    {
        if (Guid.TryParse(id, out var child) && child != thread)
            trace.Children.TryAdd(child, string.IsNullOrWhiteSpace(name) ? "Agent " + child.ToString("N")[^8..] : TraceJson.Caption(name));
    }

    private void Item(JsonElement p, long at)
    {
        var item = p.Field("item");
        var end = p.Number("completed_at_ms") is > 0 and var complete ? complete : at;
        var start = p.Number("started_at_ms") is > 0 and var began ? Math.Min(began, end) : end;
        var type = item.Str("type");
        if (type is "UserMessage" or "AgentMessage")
        {
            var words = item.Field("content").Words();
            if (item.Str("phase") != "analysis") dialogue.Add(words, type == "UserMessage", end, evidence.Line, DialogueSource.Item);
            evidence.Message(type, words);
            if (type == "UserMessage")
            {
                responses.Boundary(end, evidence.Line);
                messages.Add(new(words, end));
            }
            else
            {
                responses.Output(at, evidence.Line, words);
                if (item.Str("phase") == "commentary") trace.MarkProgress(agent, words, end);
            }
            return;
        }
        if (type == "SubAgentActivity")
        {
            if (item.Str("kind") is not ("spawned" or "started")) return;
            Child(item.Str("agent_thread_id"), item.Str("agent_path"));
            // A newer spawn result has only the task name; this event links the call to the agent's thread.
            spawnedThreads.TryAdd(item.Str("id"), item.Str("agent_thread_id"));
            return;
        }
        if (CodexToolItem.Read(item, agent, cwd, trace, start, end) is not { } call) return;
        foreach (var child in call.LinkedAgents) Child(child, "");
        trace.Observe(start);
        trace.Observe(end);
        runtimeIds.Add(item.Str("id"));
        structured.Add((item.Str("id"), call with { Id = evidence.Line, EmissionOrder = evidence.Line }));
        evidence.Record(evidence.Line, item, cwd, call.Failed);
    }

    internal void Finish()
    {
        responses.Boundary(trace.Last, evidence.Line);
        var expanded = AddStructuredCalls();
        var ends = structured.Select(row => row.Call.End).Order().ToArray();
        foreach (var (id, tool, call) in raw)
        {
            if (runtimeIds.Contains(id) || expanded.Contains(call.EmissionOrder)) continue;
            if (tool is "exec_command" or "apply_patch" && HasNestedCall(call)) continue;
            trace.Calls.Add(call with { Response = responses.Resolve(call.Response) });
        }
        var prompts = messages.Count > 0 ? messages : userEvents.Count > 0 ? userEvents : legacyMessages;
        foreach (var message in prompts) trace.MarkTask(agent, message.Title, message.At);
        foreach (var (id, tool) in pending)
            if (!runtimeIds.Contains(id))
                trace.AddPending(agent, tool with { Response = responses.Resolve(tool.Response) });

        bool HasNestedCall(TraceCall call)
        {
            var i = Array.BinarySearch(ends, call.Start);
            if (i < 0) i = ~i;
            return i < ends.Length && ends[i] <= call.End;
        }
    }

    private HashSet<int> AddStructuredCalls()
    {
        var rawCalls = raw.ToLookup(row => row.Id, row => row.Call);
        var windows = envelopes.OrderBy(window => window.Start).ToArray();
        var expanded = new HashSet<int>();
        var active = new PriorityQueue<(long Start, long End, int Order, ResponseKey? Key), (long, int)>();
        var next = 0;
        foreach (var (id, call) in structured.OrderBy(row => row.Call.Start).ThenBy(row => row.Call.EmissionOrder))
        {
            var rawCall = rawCalls[id].FirstOrDefault();
            var pendingCall = pending.GetValueOrDefault(id);
            var start = RecordedStart(call, rawCall, pendingCall);
            while (next < windows.Length && windows[next].Start <= start)
            {
                var window = windows[next++];
                active.Enqueue(window, (-window.Start, -window.Order));
            }
            while (active.TryPeek(out var candidate, out _) && candidate.End < start) active.Dequeue();
            var (response, order) = responses.Tool(id);
            if (response == null && active.TryPeek(out var envelope, out _))
            {
                (response, order) = (envelope.Key, envelope.Order);
                expanded.Add(order);
            }
            response ??= responses.Runtime(start);
            var toolName = call.ToolName;
            if (string.IsNullOrEmpty(toolName))
                toolName = rawCall?.ToolName ?? pendingCall?.Name;
            trace.Calls.Add(call with
            {
                Start = start,
                Response = responses.Resolve(response) ?? responses.Missing(start, call.Id),
                EmissionOrder = order == 0 ? call.EmissionOrder : order,
                JavaScript = scripts.GetValueOrDefault(order),
                ToolName = toolName,
                LinkedAgents = call.LinkedAgents.Count > 0 ? call.LinkedAgents : rawCall?.LinkedAgents ?? []
            });
        }
        return expanded;
    }

    private long RecordedStart(TraceCall call, TraceCall? rawCall, PendingTool? pendingCall) =>
        trace.Offline ? Math.Min(call.Start, rawCall?.Start ?? pendingCall?.Start ?? call.Start) : call.Start;
}

// @implements agent-session-overview, agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.Sessions;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

using Json;
using ToolCalls;
using Trace;

internal sealed class CodexTraceReader(TraceRecords trace, string agent, Guid thread, string directory, TranscriptStream stream)
{
    private sealed record ToolEnvelope(long Start, long End, int Order, int ResultOrder, ResponseKey? Key);
    private readonly Dictionary<string, PendingTool> pending = [];
    private readonly List<(string Id, TraceCall Call)> structured = [];
    private readonly HashSet<string> runtimeIds = [];
    private readonly List<(string Id, string Tool, TraceCall Call)> raw = [];
    private readonly Dictionary<int, string> scripts = [];
    private readonly List<ToolEnvelope> envelopes = [];
    private readonly CodexFileResults fileResults = new();
    private readonly CodexResponses responses = new(trace, agent, thread);
    private readonly CodexDialogue dialogue = new(trace, agent);
    private string cwd = directory;
    private int copiedHistoryEnd;
    private readonly Dictionary<string, string> spawnedThreads = [];

    internal void Record(JsonElement record, long at, int line)
    {
        stream.Line = line;
        var p = record.Field("payload");
        if (!IsOwn(record, p, line))
            return;
        trace.Observe(at);
        switch (record.Str("type"))
        {
            case "compacted":
                trace.ContextResets.Add(new(agent, at, line));
                break;
            case "session_meta":
            case "turn_context":
                responses.Context(p);
                if (agent == SessionTrace.MainAgent && p.Str("model") is { Length: > 0 } model)
                    trace.Model = model;
                if (p.Str("cwd") is { Length: > 0 } location)
                    cwd = location;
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
        if (Guid.TryParse(payload.Str("thread_id"), out var owner) && owner != thread)
            return false;
        if (line > 1)
            return line > copiedHistoryEnd;
        if (record.Str("type") != "session_meta")
            return true;
        // The ordinal is the zero-based line of the agent's own first record.
        if (ResponseUsageReader.Count(payload, "subagent_history_start_ordinal") is { } start)
            copiedHistoryEnd = (int)Math.Min(start, int.MaxValue);
        if (payload.Str("forked_from_id").Length > 0)
            trace.ForkedAgents.Add(agent);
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
                    Response = responses.Output(at, stream.Line, call: id),
                    Order = stream.Line,
                    JavaScript = script,
                    RecordType = p.Str("type") == "custom_tool_call" ? "Custom tool call" : "Function call",
                    Shell = TraceJson.Object(input).Str("shell")
                };
                if (script != null)
                    scripts[stream.Line] = script;
                break;
            case "function_call_output":
            case "custom_tool_call_output":
                if (pending.Remove(id, out var tool))
                {
                    responses.ToolReturned(tool.Response);
                    if (tool.Name.Split('.').Last() is "exec" or "wait" or "exec_command" or "apply_patch")
                        envelopes.Add(new(tool.Start, at, tool.Order, stream.Line, tool.Response));
                    Result(id, tool, p.Field("output").Words(), at);
                }
                break;
            case "message" when p.Str("role") == "user":
                responses.Boundary(at, stream.Line);
                dialogue.Add(p.Field("content").Words(), true, at, stream.Line, DialogueSource.Response);
                break;
            case "message" when p.Str("role") == "assistant":
                var title = p.Field("content").Words();
                responses.Output(at, stream.Line, title);
                if (p.Str("phase") != "analysis")
                    dialogue.Add(title, false, at, stream.Line, DialogueSource.Response);
                break;
            case "reasoning":
                responses.Output(at, stream.Line);
                break;
        }
    }

    private void Result(string id, PendingTool tool, string output, long at)
    {
        var toolName = tool.Name.Split('.').Last();
        fileResults.Record(tool.Name, tool.Input, output, tool.Order);
        var args = TraceJson.Object(tool.Input);
        var command = args.Str("cmd") is { Length: > 0 } cmd ? cmd : args.Str("command");
        var location = args.Str("workdir") is { Length: > 0 } dir ? dir : tool.Directory;
        var envelope = TraceJson.Object(output);
        var (_, exit) = CodexCommandResult.Read(output, envelope);
        var spawnedId = "";
        if (tool.Name.EndsWith("spawn_agent", StringComparison.Ordinal))
        {
            spawnedId = TraceJson.Object(output).Str("agent_id") is { Length: > 0 } agentId ? agentId : spawnedThreads.GetValueOrDefault(id, "");
            Child(spawnedId, args.Str("task_name"));
        }
        var failed = exit is not (null or 0) || output.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith("apply_patch verification failed", StringComparison.OrdinalIgnoreCase);
        var call = TraceRecords.Call(agent, tool with
        {
            Directory = location
        }, at, command, output, failed);
        raw.Add((id, toolName, call with
        {
            Id = stream.Line,
            DeliveredResult = (at, stream.Line),
            FileInput = RecordedToolCall.Input(tool.Name, args, tool.Input, command, tool.Shell),
            LinkedAgents = spawnedId.Length > 0 ? [spawnedId] : []
        }));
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
            if (item.Str("phase") != "analysis")
                dialogue.Add(words, type == "UserMessage", end, stream.Line, DialogueSource.Item);
            if (type == "UserMessage")
                responses.Boundary(end, stream.Line);
            else
                responses.Output(at, stream.Line, words);
            return;
        }
        if (type == "SubAgentActivity")
        {
            if (item.Str("kind") is not ("spawned" or "started"))
                return;
            Child(item.Str("agent_thread_id"), item.Str("agent_path"));
            // A newer spawn result has only the task name; this event links the call to the agent's thread.
            spawnedThreads.TryAdd(item.Str("id"), item.Str("agent_thread_id"));
            return;
        }
        if (CodexToolItem.Read(item, agent, cwd, trace, start, end) is not { } call)
            return;
        foreach (var child in call.LinkedAgents)
            Child(child, "");
        trace.Observe(start);
        trace.Observe(end);
        runtimeIds.Add(item.Str("id"));
        structured.Add((item.Str("id"), call with
        {
            Id = stream.Line,
            EmissionOrder = stream.Line
        }));
    }

    internal void Finish()
    {
        responses.Boundary(trace.Last, stream.Line);
        var expanded = AddStructuredCalls();
        var ends = structured.Select(row => row.Call.End).Order().ToArray();
        foreach (var (id, tool, call) in raw)
        {
            if (runtimeIds.Contains(id) || expanded.Contains(call.EmissionOrder))
                continue;
            if (tool is "exec_command" or "apply_patch" && HasNestedCall(call))
                continue;
            trace.Calls.Add(call with
            {
                Response = responses.Resolve(call.Response),
                FileResult = fileResults.For(call.EmissionOrder)
            });
        }
        foreach (var (id, tool) in pending)
            if (!runtimeIds.Contains(id))
                trace.AddPending(agent, tool with
                {
                    Response = responses.Resolve(tool.Response)
                });

        bool HasNestedCall(TraceCall call)
        {
            var i = Array.BinarySearch(ends, call.Start);
            if (i < 0)
                i = ~i;
            return i < ends.Length && ends[i] <= call.End;
        }
    }

    private HashSet<int> AddStructuredCalls()
    {
        var rawCalls = raw.ToLookup(row => row.Id, row => row.Call);
        var windows = envelopes.OrderBy(window => window.Start).ToArray();
        var expanded = new HashSet<int>();
        var active = new PriorityQueue<ToolEnvelope, (long, int)>();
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
            while (active.TryPeek(out var candidate, out _) && candidate.End < start)
                active.Dequeue();
            var (response, order) = responses.Tool(id);
            var delivered = rawCall?.DeliveredResult;
            if (response == null && active.TryPeek(out var envelope, out _))
            {
                (response, order) = (envelope.Key, envelope.Order);
                delivered = (envelope.End, envelope.ResultOrder);
                expanded.Add(order);
            }
            trace.Calls.Add(MergeStructuredCall(call, rawCall, pendingCall, start, response, order, delivered));
        }
        return expanded;
    }

    private TraceCall MergeStructuredCall(TraceCall call, TraceCall? rawCall, PendingTool? pendingCall,
        long start, ResponseKey? response, int order, (long At, int Order)? delivered)
    {
        response ??= responses.Runtime(start);
        var output = call.Output;
        if (string.IsNullOrEmpty(output))
            output = rawCall?.Output ?? output;
        var linkedAgents = call.LinkedAgents.Count > 0 ? call.LinkedAgents : rawCall?.LinkedAgents ?? [];
        return call with
        {
            Start = start,
            Response = responses.Resolve(response) ?? responses.Missing(start, call.Id),
            EmissionOrder = order == 0 ? call.EmissionOrder : order,
            DeliveredResult = delivered,
            Output = output,
            FileInput = StructuredFileInput(call.FileInput, rawCall?.FileInput, pendingCall),
            FileResult = CodexToolCall.MergeResult(call.FileResult,
                rawCall == null ? null : fileResults.For(rawCall.EmissionOrder)),
            JavaScript = scripts.GetValueOrDefault(order),
            ToolName = StructuredToolName(call.ToolName, rawCall, pendingCall),
            LinkedAgents = linkedAgents
        };
    }

    private static string? StructuredToolName(string? name, TraceCall? rawCall, PendingTool? pendingCall) =>
        string.IsNullOrEmpty(name) ? rawCall?.ToolName ?? pendingCall?.Name : name;

    private static ToolInput? StructuredFileInput(ToolInput? input, ToolInput? originalInput, PendingTool? pendingCall)
    {
        if (input == null)
            return null;
        if (originalInput == null && pendingCall != null)
            originalInput = RecordedToolCall.Input(pendingCall.Name, TraceJson.Object(pendingCall.Input), pendingCall.Input);
        return originalInput == null ? input : CodexToolCall.MergeInput(input, originalInput);
    }

    private static long RecordedStart(TraceCall call, TraceCall? rawCall, PendingTool? pendingCall) =>
        Math.Min(call.Start, rawCall?.Start ?? pendingCall?.Start ?? call.Start);
}

// @implements agent-session-overview, agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.Sessions;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

using Json;
using ToolCalls;
using Trace;

internal sealed partial class CodexTraceReader(TraceRecords trace, string agent, Guid thread, string directory, TranscriptStream stream)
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
    private readonly CodexDialogue dialogue = new(trace);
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
            case "session_meta" or "turn_context":
                Context(p);
                break;
            case "token_usage_record":
                responses.Usage(p, at, line);
                break;
            case "response_item":
                Response(p, at);
                break;
            case "event_msg":
                Event(p, at, line);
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

    private void Context(JsonElement p)
    {
        responses.Context(p);
        if (agent == SessionTrace.MainAgent && p.Str("model") is { Length: > 0 } model)
            trace.Model = model;
        if (p.Str("cwd") is { Length: > 0 } location)
            cwd = location;
    }

    private void Event(JsonElement p, long at, int line)
    {
        switch (p.Str("type"))
        {
            case "token_count":
                responses.LegacyUsage(p.Field("info"), at, line);
                break;
            case "task_started" or "task_complete" or "turn_aborted":
                responses.Boundary(at, line);
                break;
            case "item_completed":
                Item(p, at);
                break;
            case "user_message":
                responses.Boundary(at, line);
                dialogue.Add(new(agent, p.Str("message"), true, at, line), DialogueSource.Event);
                break;
            case "agent_message" when p.Str("phase") != "analysis":
                dialogue.Add(new(agent, p.Str("message"), false, at, line), DialogueSource.Event);
                break;
        }
    }

    private void Response(JsonElement p, long at)
    {
        switch (p.Str("type"))
        {
            case "function_call" or "custom_tool_call":
                ToolCall(p, at);
                break;
            case "function_call_output" or "custom_tool_call_output":
                ToolOutput(p, at);
                break;
            case "message" when p.Str("role") == "user":
                responses.Boundary(at, stream.Line);
                dialogue.Add(new(agent, p.Field("content").Words(), true, at, stream.Line), DialogueSource.Response);
                break;
            case "message" when p.Str("role") == "assistant":
                AssistantMessage(p, at);
                break;
            case "reasoning":
                responses.Output(at, stream.Line);
                break;
        }
    }

    private void ToolCall(JsonElement p, long at)
    {
        var id = p.Str("call_id");
        var custom = p.Str("type") == "custom_tool_call";
        var input = p.Str("arguments") is { Length: > 0 } args ? args : p.Str("input");
        var script = custom && p.Str("name") is "exec" or "functions.exec" ? input : null;
        pending[id] = new(p.Str("name"), input, at, cwd)
        {
            Response = responses.Output(at, stream.Line, call: id),
            Order = stream.Line,
            JavaScript = script,
            RecordType = custom ? "Custom tool call" : "Function call",
            Shell = TraceJson.Object(input).Str("shell")
        };
        if (script != null)
            scripts[stream.Line] = script;
    }

    private void ToolOutput(JsonElement p, long at)
    {
        var id = p.Str("call_id");
        if (!pending.Remove(id, out var tool))
            return;
        responses.ToolReturned(tool.Response);
        if (tool.Name.Split('.').Last() is "exec" or "wait" or "exec_command" or "apply_patch")
            envelopes.Add(new(tool.Start, at, tool.Order, stream.Line, tool.Response));
        Result(id, tool, p.Field("output").Words(), at);
    }

    private void AssistantMessage(JsonElement p, long at)
    {
        var title = p.Field("content").Words();
        responses.Output(at, stream.Line, title);
        if (p.Str("phase") != "analysis")
            dialogue.Add(new(agent, title, false, at, stream.Line), DialogueSource.Response);
    }

    private void Result(string id, PendingTool tool, string output, long at)
    {
        fileResults.Record(tool.Name, tool.Input, output, tool.Order);
        var args = TraceJson.Object(tool.Input);
        var command = args.Str("cmd") is { Length: > 0 } cmd ? cmd : args.Str("command");
        var location = args.Str("workdir") is { Length: > 0 } dir ? dir : tool.Directory;
        var spawnedId = tool.Name.EndsWith("spawn_agent", StringComparison.Ordinal) ? SpawnedAgent(id, args, output) : "";
        var call = TraceRecords.Call(agent, tool with
        {
            Directory = location
        }, command, new(at, output, IsFailedOutput(output)));
        raw.Add((id, tool.Name.Split('.').Last(), call with
        {
            Id = stream.Line,
            DeliveredResult = (at, stream.Line),
            FileInput = RecordedToolCall.Input(new(tool.Name, args, tool.Input, command, tool.Shell)),
            LinkedAgents = spawnedId.Length > 0 ? [spawnedId] : []
        }));
    }

    private static bool IsFailedOutput(string output)
    {
        var (_, exit) = CodexCommandResult.Read(output, TraceJson.Object(output));
        return exit is not (null or 0) || output.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith("apply_patch verification failed", StringComparison.OrdinalIgnoreCase);
    }

    private string SpawnedAgent(string callId, JsonElement args, string output)
    {
        var spawnedId = TraceJson.Object(output).Str("agent_id") is { Length: > 0 } agentId ? agentId : spawnedThreads.GetValueOrDefault(callId, "");
        Child(spawnedId, args.Str("task_name"));
        return spawnedId;
    }

    private void Child(string id, string name)
    {
        if (Guid.TryParse(id, out var child) && child != thread)
            trace.Children.TryAdd(child, string.IsNullOrWhiteSpace(name) ? "Agent " + child.ToString("N")[^8..] : TraceJson.Caption(name));
    }

    private void Item(JsonElement p, long at)
    {
        var item = p.Field("item");
        var timing = CodexItemTiming.Read(p, at);
        switch (item.Str("type"))
        {
            case "UserMessage" or "AgentMessage":
                ItemMessage(item, at, timing.End);
                break;
            case "SubAgentActivity":
                SubAgentActivity(item);
                break;
            default:
                ToolItem(item, timing);
                break;
        }
    }

    private void ItemMessage(JsonElement item, long at, long end)
    {
        var user = item.Str("type") == "UserMessage";
        var words = item.Field("content").Words();
        if (item.Str("phase") != "analysis")
            dialogue.Add(new(agent, words, user, end, stream.Line), DialogueSource.Item);
        if (user)
            responses.Boundary(end, stream.Line);
        else
            responses.Output(at, stream.Line, words);
    }

    private void SubAgentActivity(JsonElement item)
    {
        if (item.Str("kind") is not ("spawned" or "started"))
            return;
        Child(item.Str("agent_thread_id"), item.Str("agent_path"));
        // A newer spawn result has only the task name; this event links the call to the agent's thread.
        spawnedThreads.TryAdd(item.Str("id"), item.Str("agent_thread_id"));
    }

    private void ToolItem(JsonElement item, CodexItemTiming timing)
    {
        if (CodexToolItem.Read(item, agent, cwd, timing) is not { } call)
            return;
        foreach (var child in call.LinkedAgents)
            Child(child, "");
        trace.Observe(timing.Start);
        trace.Observe(timing.End);
        runtimeIds.Add(item.Str("id"));
        structured.Add((item.Str("id"), call with
        {
            Id = stream.Line,
            EmissionOrder = stream.Line
        }));
    }
}

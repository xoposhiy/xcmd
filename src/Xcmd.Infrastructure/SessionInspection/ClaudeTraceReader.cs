// @implements agent-session-overview, agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.Sessions;

namespace Xcmd.Infrastructure.SessionInspection;

using Json;
using ToolCalls;
using Trace;

internal sealed class ClaudeTraceReader(TraceRecords trace, string agent, string directory, TranscriptStream stream,
    string? forkCall = null)
{
    private sealed record AssistantToolContext(JsonElement Result, JsonElement Content, string WorkingDirectory, long At, ResponseKey? Response);
    private readonly Dictionary<string, PendingTool> pending = [];
    private readonly HashSet<string> tools = [];
    private readonly HashSet<(string Id, string Text)> assistantMessages = [];
    internal void Finish()
    {
        foreach (var tool in pending.Values)
            trace.AddPending(agent, tool);
    }

    internal void Record(JsonElement record, long at, int line)
    {
        stream.Line = line;
        var kind = record.Str("type");
        if (kind is not ("assistant" or "user" or "system"))
            return;
        if (kind == "system" && record.Str("subtype") == "compact_boundary")
            trace.ContextResets.Add(new(agent, at, line));
        var message = record.Field("message");
        // A fork's file starts with a copy of the parent's response that spawned it; the parent reader already reads it.
        if (kind == "assistant" && forkCall != null &&
            message.Field("content").Items().Any(part => part.Str("type") == "tool_use" && part.Str("id") == forkCall))
            return;
        trace.Observe(at);
        var cwd = record.Str("cwd") is { Length: > 0 } location ? location : directory;
        var content = message.Field("content");
        var meta = record.Field("isMeta").ValueKind == JsonValueKind.True;
        if (kind == "user" && !meta)
            User(content, at);
        var response = kind == "assistant" ? Assistant(message, at, line, meta) : null;
        RecordCalls(new(record.Field("toolUseResult"), content, cwd, at, response));
    }

    private ResponseKey? Assistant(JsonElement message, long at, int line, bool meta)
    {
        var content = message.Field("content");
        var model = message.Str("model");
        if (model == "<synthetic>")
            return null;
        if (!meta)
            RecordDialogue(message, at, line);
        if (agent == SessionTrace.MainAgent && model.Length > 0)
            trace.Model = model;
        return RecordResponse(message, model, at, line);
    }

    private void User(JsonElement content, long at)
    {
        var words = content.Words();
        if (TraceRecords.IsUserText(words))
            trace.Dialogue.Add(new(agent, words, true, at, stream.Line));
    }

    private void RecordDialogue(JsonElement message, long at, int line)
    {
        var words = message.Field("content").Words();
        if (string.IsNullOrWhiteSpace(words))
            return;
        var id = message.Str("id");
        if (id.Length == 0 || assistantMessages.Add((id, words)))
            trace.Dialogue.Add(new(agent, words, false, at, line));
    }

    private void RecordCalls(AssistantToolContext context)
    {
        var singleResult = context.Content.Items().Count(part => part.Str("type") == "tool_result") == 1;
        foreach (var part in context.Content.Items())
        {
            if (part.Str("type") == "tool_use" && tools.Add(part.Str("id")))
            {
                var input = part.Field("input");
                var name = part.Str("name");
                pending[part.Str("id")] = new(name, input.ToString(), context.At, context.WorkingDirectory)
                {
                    Response = context.Response,
                    Order = stream.Line,
                    RecordType = "Tool use",
                    Summary = ClaudeToolSummary.FromInput(name, input)
                };
            }
            if (part.Str("type") == "tool_result" && pending.Remove(part.Str("tool_use_id"), out var tool))
                Result(part, singleResult ? context.Result : default, tool, context.At);
        }
    }

    private ResponseKey RecordResponse(JsonElement message, string model, long at, int line)
    {
        var id = message.Str("id");
        var key = id.Length > 0 ? new("Claude", id)
            : new ResponseKey("Claude:" + agent, line.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (id.Length > 0)
            key = new(stream.Name, id);
        var cost = SessionApiPrices.Price("anthropic", model, ResponseUsageReader.Claude(message.Field("usage")));
        var words = message.Field("content").Words();
        var title = words.Trim();
        var caption = title.Length == 0 ? null : title;
        if (!trace.Responses.TryGetValue(key, out var previous))
            trace.Responses.Add(key, new(key, agent, at, caption, cost)
            {
                EmissionOrder = line
            });
        else
            trace.Responses[key] = previous with
            {
                Message = previous.Message ?? caption,
                Cost = cost.Usage != null ? cost : previous.Cost
            };
        return key;
    }

    private void Result(JsonElement part, JsonElement result, PendingTool tool, long at)
    {
        var input = TraceJson.Object(tool.Input);
        var content = part.Field("content");
        var fileResult = ClaudeToolCall.ReadResult(part, result);
        var command = input.Str("command");
        var call = TraceRecords.Call(agent, tool, command, new(at, fileResult.Output ?? "", fileResult.Status == ToolStatus.Failed)) with
        {
            Id = stream.Line,
            FileResult = fileResult
        };
        trace.Calls.Add(WithActivityDetails(call, input, content, result));
    }

    private static TraceCall WithActivityDetails(TraceCall call, JsonElement input, JsonElement content, JsonElement result)
    {
        var child = call.ToolName is "Agent" or "Task" ? result.Str("agentId") : "";
        return call with
        {
            InvokedSkill = call.ToolName == "Skill" && !call.Failed ? input.Str("skill") : null,
            HasMedia = content.Items().Any(p => p.Str("type") is "image" or "document"),
            LinkedAgents = child.Length > 0 ? [child] : []
        };
    }
}

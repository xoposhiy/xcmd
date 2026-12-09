// @implements inspect-agent-session
using System.Text.Json;
using Xcmd.Core;

namespace Xcmd.Infrastructure;

internal sealed class ClaudeTraceReader(TraceRecords trace, string agent, string directory, ClassificationEvidence evidence,
    string? forkCall = null)
{
    private readonly Dictionary<string, PendingTool> pending = [];
    private readonly HashSet<string> tools = [];
    private readonly HashSet<(string Id, string Text)> assistantMessages = [];
    private int toolOrder;
    internal void Finish()
    {
        foreach (var tool in pending.Values) trace.AddPending(agent, tool);
    }

    internal void Record(JsonElement record, long at, int line)
    {
        evidence.Line = line;
        var kind = record.Str("type");
        if (kind is not ("assistant" or "user" or "system")) return;
        if (kind == "system" && record.Str("subtype") == "compact_boundary") trace.ContextResets.Add(new(agent, at, line));
        var message = record.Field("message");
        // A fork's file starts with a copy of the parent's response that spawned it; the parent reader already reads it.
        if (kind == "assistant" && forkCall != null &&
            message.Field("content").Items().Any(part => part.Str("type") == "tool_use" && part.Str("id") == forkCall)) return;
        trace.Observe(at);
        var cwd = record.Str("cwd") is { Length: > 0 } location ? location : directory;
        var content = message.Field("content");
        var meta = record.Field("isMeta").ValueKind == JsonValueKind.True;
        if (kind == "user" && !meta) User(content, at);
        var response = kind == "assistant" ? Assistant(message, at, line, meta) : null;
        RecordCalls(record.Field("toolUseResult"), content, cwd, at, response);
    }

    private ResponseKey? Assistant(JsonElement message, long at, int line, bool meta)
    {
        var content = message.Field("content");
        if (!meta) evidence.Message("AgentMessage", content.Words());
        if (message.Str("stop_reason") != "end_turn")
            trace.MarkProgress(agent, string.Join(" ", content.Items().Where(p => p.Str("type") == "text").Select(p => p.Str("text"))), at);
        var model = message.Str("model");
        if (model == "<synthetic>") return null;
        if (trace.Offline && !meta) RecordDialogue(message, at, line);
        if (agent == SessionTrace.MainAgent && model.Length > 0) trace.Model = model;
        return RecordResponse(message, model, at, line);
    }

    private void User(JsonElement content, long at)
    {
        var words = content.Words();
        evidence.Message("UserMessage", words);
        trace.MarkTask(agent, words, at);
        if (trace.Offline && TraceRecords.IsUserText(words)) trace.Dialogue.Add(new(agent, words, true, at, evidence.Line));
    }

    private void RecordDialogue(JsonElement message, long at, int line)
    {
        var words = message.Field("content").Words();
        if (string.IsNullOrWhiteSpace(words)) return;
        var id = message.Str("id");
        if (id.Length == 0 || assistantMessages.Add((id, words))) trace.Dialogue.Add(new(agent, words, false, at, line));
    }

    private void RecordCalls(JsonElement result, JsonElement content, string cwd, long at, ResponseKey? response)
    {
        var singleResult = content.Items().Count(part => part.Str("type") == "tool_result") == 1;
        foreach (var part in content.Items())
        {
            if (part.Str("type") == "tool_use" && tools.Add(part.Str("id")))
            {
                var input = part.Field("input");
                var name = part.Str("name");
                pending[part.Str("id")] = new(name, input.ToString(), at, cwd)
                {
                    Response = response,
                    Order = trace.Offline ? evidence.Line : ++toolOrder,
                    RecordType = "Tool use",
                    Summary = trace.Offline ? ClaudeToolSummary.FromInput(name, input) : null
                };
                trace.MarkStep(agent, input.Field("todos"), at);
            }
            if (part.Str("type") == "tool_result" && pending.Remove(part.Str("tool_use_id"), out var tool))
                Result(part, singleResult ? result : default, tool, at);
        }
    }

    private ResponseKey RecordResponse(JsonElement message, string model, long at, int line)
    {
        var id = message.Str("id");
        var key = id.Length > 0 ? new("Claude", id)
            : new ResponseKey("Claude:" + agent, line.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (trace.Offline && id.Length > 0) key = new(evidence.Stream, id);
        var cost = SessionApiPrices.Price("anthropic", model, ResponseUsageReader.Claude(message.Field("usage")));
        var words = message.Field("content").Words();
        var title = trace.Offline ? words.Trim() : TraceJson.Caption(words);
        var caption = title.Length == 0 ? null : title;
        if (!trace.Responses.TryGetValue(key, out var previous))
            trace.Responses.Add(key, new(key, agent, at, caption, cost) { EmissionOrder = line });
        else
            trace.Responses[key] = previous with { Message = previous.Message ?? caption, Cost = cost.Usage != null ? cost : previous.Cost };
        return key;
    }

    private void Result(JsonElement part, JsonElement result, PendingTool tool, long at)
    {
        var input = TraceJson.Object(tool.Input);
        var content = part.Field("content");
        var files = trace.FileCoverageStudy ? ToolEvidence.ClaudeFiles(input, result, content, tool.Name, tool.Directory, trace.Project) : [];
        var body = result.Str("stdout") is { Length: > 0 } stdout ? stdout + "\n" + result.Str("stderr") : content.Words();
        var exitCode = ExitCode(result);
        var failed = part.Field("is_error").ValueKind == JsonValueKind.True || (trace.Offline && exitCode is not (null or 0));
        var status = failed ? "failed" : "completed";
        var command = input.Str("command");
        CoverageInput? review = null;
        if (trace.FileCoverageStudy && tool.Name is "Bash" or "PowerShell")
            review = CoverageRouting.Shell(tool.Name, command, body, status, tool.Directory, trace.Project, failed ? [] : files);
        else if (trace.FileCoverageStudy && files.Length == 0 && (tool.Name != "Read" || LegacyRead(result, body, failed)))
            review = CoverageRouting.Other(tool.Name, tool.Input, body, status, tool.Directory, trace.Project);
        var id = trace.Offline ? evidence.Line : evidence.Calls.Count + 1;
        var outcome = new ToolOutcome(body, status, failed, exitCode, result);
        evidence.Result(id, tool, command, outcome, part.Str("tool_use_id"));
        var call = TraceRecords.Call(agent, tool, at, command, body, files, failed) with { Review = review, Id = id };
        trace.Calls.Add(trace.Offline ? WithActivityDetails(call, input, content, result) : call);
    }

    private static int? ExitCode(JsonElement result)
    {
        var exit = result.Field("exitCode");
        if (exit.ValueKind != JsonValueKind.Number) exit = result.Field("exit_code");
        return exit.ValueKind == JsonValueKind.Number && exit.TryGetInt32(out var code) ? code : null;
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

    private static bool LegacyRead(JsonElement result, string body, bool failed) => !failed && result.ValueKind != JsonValueKind.Object &&
        body.Length > 0 && !body.Contains("unchanged since", StringComparison.OrdinalIgnoreCase);
}

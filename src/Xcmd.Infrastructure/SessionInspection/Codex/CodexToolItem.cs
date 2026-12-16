// @implements agent-session-overview, agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.Sessions;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

using Json;
using ToolCalls;
using Trace;

internal readonly record struct CodexItemTiming(long Start, long End)
{
    public static CodexItemTiming Read(JsonElement payload, long at)
    {
        var end = payload.Number("completed_at_ms") is > 0 and var complete ? complete : at;
        var start = payload.Number("started_at_ms") is > 0 and var began ? Math.Min(began, end) : end;
        return new(start, end);
    }
}

internal static class CodexToolItem
{
    private sealed record ItemFields(string Name, string Input, string Command = "", string Output = "", string? Shell = null);

    internal static TraceCall? Read(JsonElement item, string agent, string cwd, CodexItemTiming timing)
    {
        var type = item.Str("type");
        if (type is "" or "Reasoning" or "AgentMessage" or "UserMessage" or "SubAgentActivity" or "ContextCompaction")
            return null;
        var fields = Fields(item, type);
        var fileInput = RecordedToolCall.Input(new(type == "McpToolCall" ? fields.Name : type,
            FileArguments(item, type, fields.Input), fields.Input, type == "CommandExecution" ? fields.Command : null, fields.Shell));
        var status = CodexToolCall.Status(item);
        var failed = status == ToolStatus.Failed;
        var hasMedia = type == "ImageView" && !failed;
        var tool = new PendingTool(fields.Name, fields.Input, timing.Start, RecordedToolCall.Directory(item, cwd))
        {
            RecordType = RecordType(type),
            Shell = fields.Shell
        };
        return TraceRecords.Call(agent, tool, fields.Command, new(timing.End, fields.Output, failed)) with
        {
            ToolName = item.Str("tool"),
            FileInput = fileInput,
            HasMedia = hasMedia,
            FileResult = new(item.Field("aggregated_output").ValueKind == JsonValueKind.String || fields.Output.Length > 0 ? fields.Output : null,
                status, RecordedToolCall.Truncated(item), hasMedia),
            McpServer = type == "McpToolCall" ? item.Str("server") : null,
            LinkedAgents = SpawnedAgents(item)
        };
    }

    internal static string[] SpawnedAgents(JsonElement item) =>
        item.Str("type") == "CollabAgentToolCall" && item.Str("tool").Contains("spawn", StringComparison.OrdinalIgnoreCase)
            ? item.Field("receiver_thread_ids").Items().Select(id => id.Words()).Where(id => id.Length > 0).ToArray()
            : [];

    private static ItemFields Fields(JsonElement item, string type) => type switch
    {
        "CommandExecution" => CommandFields(item),
        "FileChange" => new("File change", item.Field("changes").ToString()),
        "McpToolCall" => new(item.Str("tool"), item.Field("arguments").ToString(), Output: item.Field("result").Field("content").Words()),
        "CollabAgentToolCall" => new(item.Str("tool") + " agent", ""),
        "ImageView" => new("View image", item.Str("path")),
        _ => new(type, item.Field("arguments").ToString())
    };

    private static ItemFields CommandFields(JsonElement item)
    {
        var command = RecordedToolCall.CommandText(item.Field("command"));
        var shell = item.Field("command").Items().FirstOrDefault().Words();
        return new("CommandExecution", command, command, item.Str("aggregated_output"), shell);
    }

    private static JsonElement FileArguments(JsonElement item, string type, string input) => type switch
    {
        "CommandExecution" => item,
        "FileChange" => item.Field("changes"),
        _ => TraceJson.Object(input)
    };

    private static string RecordType(string type) => type switch
    {
        "CommandExecution" => "Command execution",
        "FileChange" => "File change",
        "McpToolCall" => "MCP tool call",
        "CollabAgentToolCall" => "Agent tool call",
        "ImageView" => "Image view",
        _ => type
    };
}

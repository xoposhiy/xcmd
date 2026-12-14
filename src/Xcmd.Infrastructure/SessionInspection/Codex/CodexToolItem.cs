// @implements agent-session-overview, agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.Sessions;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

using Json;
using ToolCalls;
using Trace;

internal static class CodexToolItem
{
    internal static TraceCall? Read(JsonElement item, string agent, string cwd, TraceRecords trace, long start, long end)
    {
        var type = item.Str("type");
        var name = type;
        if (name is "" or "Reasoning" or "AgentMessage" or "UserMessage" or "SubAgentActivity" or "ContextCompaction")
            return null;
        cwd = RecordedToolCall.Directory(item, cwd);
        var input = "";
        var command = "";
        var output = "";
        string? shell = null;
        switch (name)
        {
            case "CommandExecution":
                output = item.Str("aggregated_output");
                command = RecordedToolCall.CommandText(item.Field("command"));
                shell = item.Field("command").Items().FirstOrDefault().Words();
                input = command;
                break;
            case "FileChange":
                var changes = item.Field("changes");
                input = changes.ToString();
                name = "File change";
                break;
            case "McpToolCall":
                name = item.Str("tool");
                input = item.Field("arguments").ToString();
                output = item.Field("result").Field("content").Words();
                break;
            case "CollabAgentToolCall":
                name = item.Str("tool") + " agent";
                break;
            case "ImageView":
                name = "View image";
                input = item.Str("path");
                break;
            default:
                input = item.Field("arguments").ToString();
                break;
        }
        var fileArgs = type switch
        {
            "CommandExecution" => item,
            "FileChange" => item.Field("changes"),
            _ => TraceJson.Object(input)
        };
        var fileInput = RecordedToolCall.Input(type == "McpToolCall" ? name : type, fileArgs, input,
            type == "CommandExecution" ? command : null, shell);
        var status = CodexToolCall.Status(item);
        var failed = status == ToolStatus.Failed;
        var recordType = type switch
        {
            "CommandExecution" => "Command execution",
            "FileChange" => "File change",
            "McpToolCall" => "MCP tool call",
            "CollabAgentToolCall" => "Agent tool call",
            "ImageView" => "Image view",
            _ => type
        };
        var tool = new PendingTool(name, input, start, cwd) { RecordType = recordType, Shell = shell };
        return TraceRecords.Call(agent, tool, end, command, output, failed) with
        {
            ToolName = item.Str("tool"),
            FileInput = fileInput,
            HasMedia = type == "ImageView" && !failed,
            FileResult = new(item.Field("aggregated_output").ValueKind == JsonValueKind.String || output.Length > 0 ? output : null,
                status, RecordedToolCall.Truncated(item), type == "ImageView" && !failed),
            McpServer = type == "McpToolCall" ? item.Str("server") : null,
            LinkedAgents = SpawnedAgents(item)
        };
    }

    internal static string[] SpawnedAgents(JsonElement item) =>
        item.Str("type") == "CollabAgentToolCall" && item.Str("tool").Contains("spawn", StringComparison.OrdinalIgnoreCase)
            ? item.Field("receiver_thread_ids").Items().Select(id => id.Words()).Where(id => id.Length > 0).ToArray()
            : [];
}

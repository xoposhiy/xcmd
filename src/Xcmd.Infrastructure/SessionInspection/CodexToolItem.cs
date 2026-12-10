// @implements agent-session-overview
using System.Text.Json;
using Xcmd.Core;

namespace Xcmd.Infrastructure;

internal static class CodexToolItem
{
    internal static TraceCall? Read(JsonElement item, string agent, string cwd, TraceRecords trace, long start, long end)
    {
        var type = item.Str("type");
        var name = type;
        if (name is "" or "Reasoning" or "AgentMessage" or "UserMessage" or "SubAgentActivity" or "ContextCompaction") return null;
        if (item.Str("cwd") is { Length: > 0 } working) cwd = working;
        var input = "";
        var command = "";
        var output = "";
        string? shell = null;
        switch (name)
        {
            case "CommandExecution":
                output = item.Str("aggregated_output");
                command = CommandText(item.Field("command"));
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
        var failed = item.Str("status") is "failed" or "declined" || item.Number("exit_code") != 0;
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
            HasMedia = type == "ImageView" && !failed,
            McpServer = type == "McpToolCall" ? item.Str("server") : null,
            LinkedAgents = SpawnedAgents(item)
        };
    }

    internal static string[] SpawnedAgents(JsonElement item) =>
        item.Str("type") == "CollabAgentToolCall" && item.Str("tool").Contains("spawn", StringComparison.OrdinalIgnoreCase)
            ? item.Field("receiver_thread_ids").Items().Select(id => id.Words()).Where(id => id.Length > 0).ToArray()
            : [];

    internal static string CommandText(JsonElement args)
    {
        var parts = args.Items().Select(a => a.Words()).ToArray();
        return parts.Length == 0 ? args.Words() : string.Join(" ", parts.Skip(CommandSwitch(parts) + 1));
    }

    private static int CommandSwitch(string[] parts) => Array.FindIndex(parts, x => x.ToLowerInvariant() is "-command" or "-c" or "-lc" or "/c");
}

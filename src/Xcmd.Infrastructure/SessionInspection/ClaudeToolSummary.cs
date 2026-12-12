// @implements agent-session-file-actions
using System.Text.Json;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionInspection;

internal static class ClaudeToolSummary
{
    internal static string? FromInput(string name, JsonElement input)
    {
        var summary = name switch
        {
            "Grep" => Search(input, input.Str("glob")),
            "Glob" => Search(input),
            "Read" or "Write" or "Edit" or "MultiEdit" => input.Str("file_path"),
            "NotebookEdit" => input.Str("notebook_path"),
            "Bash" or "PowerShell" => input.Str("command"),
            "WebSearch" => input.Str("query"),
            "WebFetch" => input.Str("url"),
            "Agent" or "Task" => input.Str("description"),
            "Skill" => input.Str("skill"),
            "TaskCreate" or "TaskUpdate" => input.Str("subject"),
            _ => ""
        };
        return string.IsNullOrWhiteSpace(summary) ? null : summary;
    }

    private static string Search(JsonElement input, string glob = "") => string.Join("  ·  ",
        new[] { input.Str("pattern"), input.Str("path"), glob }.Where(value => !string.IsNullOrWhiteSpace(value)));
}

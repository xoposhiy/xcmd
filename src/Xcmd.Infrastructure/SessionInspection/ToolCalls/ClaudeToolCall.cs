// @implements agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionInspection.ToolCalls;

internal static class ClaudeToolCall
{
    internal static ToolInput? TryReadInput(ToolInputRequest request) => request.Name switch
    {
        "bash" => RecordedToolCall.ReadShell(request.Arguments, request.Command, request.Shell, ShellKind.Bash),
        "powershell" => RecordedToolCall.ReadShell(request.Arguments, request.Command, request.Shell, ShellKind.PowerShell),
        _ => null
    };

    internal static ToolResult ReadResult(JsonElement part, JsonElement result)
    {
        var content = part.Field("content");
        var stdout = result.Field("stdout");
        var delivered = content.ValueKind == JsonValueKind.Undefined ? null : content.Words();
        var persisted = result.Str("persistedOutputPath").Length != 0 ||
            delivered?.StartsWith("<persisted-output>", StringComparison.Ordinal) == true;
        var output = !persisted && stdout.ValueKind == JsonValueKind.String
            ? stdout.GetString() + "\n" + result.Str("stderr") : delivered;
        var media = content.Items().Any(p => p.Str("type") is "image" or "document");
        return new(output, Status(part, result, media), persisted || RecordedToolCall.Truncated(result), media);
    }

    private static ToolStatus? Status(JsonElement part, JsonElement result, bool media)
    {
        var exit = RecordedToolCall.Number(result, "exitCode") ?? RecordedToolCall.Number(result, "exit_code");
        var error = part.Field("is_error").ValueKind;
        if (error == JsonValueKind.True || exit is not (null or 0))
            return ToolStatus.Failed;
        return error == JsonValueKind.False || exit == 0 || media || IsTextFileResult(result) ? ToolStatus.Succeeded : null;
    }

    private static bool IsTextFileResult(JsonElement result) =>
        result.Str("type") == "text" && result.Field("file").Field("content").ValueKind == JsonValueKind.String;
}

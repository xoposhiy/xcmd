// @implements agent-session-file-actions
using System.Text.Json;
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionInspection.ToolCalls;

internal static class CodexToolCall
{
    internal static ToolInput? TryReadInput(ToolInputRequest request) => request.Name switch
    {
        "apply_patch" => new FileChangesInput(Patch(request.Raw)),
        "filechange" => new FileChangesInput(Changes(request.Arguments)),
        "commandexecution" or "exec_command" or "shell_command" => RecordedToolCall.ReadShell(request.Arguments, request.Command, request.Shell),
        "imageview" => RecordedToolCall.ReadNative(request.Arguments, request.Raw),
        _ => null
    };

    internal static string? StructuredToolName(string? recordType) => recordType switch
    {
        "Command execution" => "CommandExecution",
        "File change" => "FileChange",
        "Image view" => "ImageView",
        _ => null
    };

    internal static ToolInput MergeInput(ToolInput recorded, ToolInput request) => (recorded, request) switch
    {
        (ShellInput shell, ShellInput original) => shell with
        {
            Command = shell.Command.Length > 0 ? shell.Command : original.Command,
            Shell = shell.Shell ?? original.Shell,
            OutputLimit = shell.OutputLimit ?? original.OutputLimit
        },
        _ => recorded
    };

    internal static ToolResult? MergeResult(ToolResult? recorded, ToolResult? request)
    {
        if (recorded == null || request == null)
            return recorded ?? request;
        return recorded with
        {
            Output = string.IsNullOrEmpty(recorded.Output) || recorded.Status == ToolStatus.Running
                ? request.Output ?? recorded.Output : recorded.Output,
            Status = recorded.Status is null or ToolStatus.Running ? request.Status ?? recorded.Status : recorded.Status,
            Truncated = recorded.Truncated || request.Truncated,
            HasMedia = recorded.HasMedia || request.HasMedia,
            ConfirmedChanges = recorded.ConfirmedChanges ?? request.ConfirmedChanges
        };
    }

    internal static ToolStatus? Status(JsonElement item) => item.Str("status") switch
    {
        "failed" or "declined" or "cancelled" => ToolStatus.Failed,
        "in_progress" or "running" => ToolStatus.Running,
        _ when RecordedToolCall.Number(item, "exit_code") is { } exit => exit == 0 ? ToolStatus.Succeeded : ToolStatus.Failed,
        "completed" or "succeeded" => ToolStatus.Succeeded,
        _ => null
    };

    internal static ToolResult PatchResult(ToolResult result)
    {
        var output = result.Output ?? "";
        var receipt = Regex.Match(output, @"(?im)^Success\.[ \t]*Updated the following files:[ \t]*\r?$");
        if (!receipt.Success)
            return result;
        var confirmed = Regex.Matches(output[(receipt.Index + receipt.Length)..], @"(?m)^([AMD]) (.+?)\r?$").Select(m =>
            new FileChange(m.Groups[2].Value, Kind(m.Groups[1].Value))).ToArray();
        return result with
        {
            Status = result.Status ?? ToolStatus.Succeeded,
            ConfirmedChanges = confirmed
        };
    }

    private static FileChange[] Changes(JsonElement args) => args.ValueKind == JsonValueKind.Object
        ? args.EnumerateObject().Select(change => Change(change.Name, Kind(change.Value.Str("type")), change.Value.Str("move_path"))).ToArray()
        : args.Items().Where(change => change.Str("path").Length > 0)
            .Select(change => Change(change.Str("path"), Kind(change.Str("kind")), change.Str("move_path"))).ToArray();

    private static FileChange Change(string path, FileChangeKind kind, string destination) => destination.Length == 0
        ? new(path, kind) : new(path, FileChangeKind.Move, destination);

    private static FileChangeKind Kind(string name) => name.ToLowerInvariant() switch
    {
        "a" or "add" => FileChangeKind.Add,
        "d" or "delete" => FileChangeKind.Delete,
        _ => FileChangeKind.Update
    };

    private static FileChange[] Patch(string text) => Regex.Matches(text,
        @"(?m)^\*\*\* (Add|Update|Delete) File: ([^\r\n]+)(?:\r?\n\*\*\* Move to: ([^\r\n]+))?")
        .Select(match => Change(match.Groups[2].Value, Kind(match.Groups[1].Value), match.Groups[3].Value)).ToArray();
}

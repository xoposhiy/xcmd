// @implements agent-session-file-actions
using System.Text.Json;
using System.Text.RegularExpressions;
using Xcmd.Core;
using Xcmd.Core.SessionFileActions;

namespace Xcmd.Infrastructure;

internal static class RecordedToolCall
{
    internal static ToolCall FromTrace(TraceCall call, string project)
    {
        var tool = call.RecordType switch
        {
            "Command execution" => "CommandExecution",
            "File change" => "FileChange",
            "Image view" => "ImageView",
            _ => call.ToolName ?? ""
        };
        var raw = call.Input ?? "";
        var args = TraceJson.Object(raw);
        var directory = Directory(args, call.WorkingDirectory ?? project);
        var sourceName = string.IsNullOrEmpty(call.ToolName) ? tool : call.ToolName;
        return new(sourceName, directory, call.FileInput ?? Input(tool, args, raw, call.Command, call.Shell),
            call.FileResult ?? (call.Completed ? new(call.Output, call.Failed ? ToolStatus.Failed : null, HasMedia: call.HasMedia) : null));
    }

    internal static ToolInput Input(string tool, JsonElement args, string raw, string? command = null, string? shell = null)
    {
        var name = tool.Split('.')[^1].ToLowerInvariant();
        if (name is "apply_patch") return new FileChangesInput(Patch(raw));
        if (name is "filechange") return new FileChangesInput(Changes(args));
        if (name is "bash" or "powershell" or "commandexecution" or "exec_command" or "shell_command")
        {
            var commandArg = args.Field("command");
            command ??= args.Str("cmd") is { Length: > 0 } cmd ? cmd : CodexToolItem.CommandText(commandArg);
            shell ??= args.Str("shell") is { Length: > 0 } named ? named : commandArg.Items().FirstOrDefault().Words();
            return new ShellInput(command, Shell(name, shell), Number(args, "max_output_tokens"));
        }
        var path = name == "imageview" ? raw : Path(args);
        return new NativeInput(path, Number(args, "offset"), Number(args, "limit"), args.Str("output_mode"));
    }

    internal static string Directory(JsonElement args, string fallback) =>
        args.Str("workdir") is { Length: > 0 } dir ? dir : args.Str("cwd") is { Length: > 0 } cwd ? cwd : fallback;

    internal static ToolInput Merge(ToolInput recorded, ToolInput request) => (recorded, request) switch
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
        if (recorded == null || request == null) return recorded ?? request;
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
        _ when Number(item, "exit_code") is { } exit => exit == 0 ? ToolStatus.Succeeded : ToolStatus.Failed,
        "completed" or "succeeded" => ToolStatus.Succeeded,
        _ => null
    };

    internal static int? Number(JsonElement item, string key) =>
        item.Field(key) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;

    internal static bool Truncated(JsonElement result)
    {
        var metadata = result.Field("metadata");
        return result.Field("truncated").ValueKind == JsonValueKind.True ||
            result.Field("is_truncated").ValueKind == JsonValueKind.True ||
            result.Field("isTruncated").ValueKind == JsonValueKind.True ||
            metadata.ValueKind == JsonValueKind.Object && Truncated(metadata);
    }

    internal static ToolResult ClaudeResult(JsonElement part, JsonElement result)
    {
        var content = part.Field("content");
        var stdout = result.Field("stdout");
        var delivered = content.ValueKind == JsonValueKind.Undefined ? null : content.Words();
        var persisted = result.Str("persistedOutputPath").Length != 0 ||
            delivered?.StartsWith("<persisted-output>", StringComparison.Ordinal) == true;
        var output = !persisted && stdout.ValueKind == JsonValueKind.String
            ? stdout.GetString() + "\n" + result.Str("stderr") : delivered;
        var media = content.Items().Any(p => p.Str("type") is "image" or "document");
        return new(output, ClaudeStatus(part, result, media), persisted || Truncated(result), media);
    }

    private static ToolStatus? ClaudeStatus(JsonElement part, JsonElement result, bool media)
    {
        var exit = Number(result, "exitCode") ?? Number(result, "exit_code");
        var error = part.Field("is_error").ValueKind;
        if (error == JsonValueKind.True || exit is not (null or 0)) return ToolStatus.Failed;
        return error == JsonValueKind.False || exit == 0 || media ? ToolStatus.Succeeded : null;
    }

    internal static ToolResult PatchResult(ToolResult result)
    {
        var output = result.Output ?? "";
        var receipt = Regex.Match(output, @"(?im)^Success\.[ \t]*Updated the following files:[ \t]*\r?$");
        if (!receipt.Success) return result;
        var confirmed = Regex.Matches(output[(receipt.Index + receipt.Length)..], @"(?m)^([AMD]) (.+?)\r?$").Select(m =>
            new FileChange(m.Groups[2].Value, Kind(m.Groups[1].Value))).ToArray();
        return result with { Status = result.Status ?? ToolStatus.Succeeded, ConfirmedChanges = confirmed };
    }

    private static ShellKind? Shell(string tool, string shell)
    {
        var name = shell.Replace('\\', '/').Split('/')[^1].ToLowerInvariant().Replace(".exe", "");
        if (name is "pwsh" or "powershell" || tool == "powershell") return ShellKind.PowerShell;
        if (name == "cmd") return ShellKind.CommandPrompt;
        return name is "bash" or "sh" or "zsh" || tool == "bash" ? ShellKind.Bash : null;
    }

    private static string Path(JsonElement args) => args.Str("file_path") is { Length: > 0 } file ? file :
        args.Str("notebook_path") is { Length: > 0 } notebook ? notebook : args.Str("path");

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

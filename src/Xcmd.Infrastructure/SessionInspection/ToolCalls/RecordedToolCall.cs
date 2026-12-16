// @implements agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.Sessions;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionInspection.ToolCalls;

internal sealed record ToolInputRequest(string Name, JsonElement Arguments, string Raw, string? Command = null, string? Shell = null);

internal static class RecordedToolCall
{
    internal static ToolCall FromTrace(TraceCall call, string project)
    {
        var tool = CodexToolCall.StructuredToolName(call.RecordType) ?? call.ToolName ?? "";
        var raw = call.Input ?? "";
        var args = TraceJson.Object(raw);
        var directory = Directory(args, call.WorkingDirectory ?? project);
        var sourceName = string.IsNullOrEmpty(call.ToolName) ? tool : call.ToolName;
        return new(sourceName, directory, call.FileInput ?? Input(new(tool, args, raw, call.Command, call.Shell)),
            call.FileResult ?? (call.Completed ? new(call.Output, call.Failed ? ToolStatus.Failed : null, HasMedia: call.HasMedia) : null));
    }

    internal static ToolInput Input(ToolInputRequest request)
    {
        var name = request.Name.Split('.')[^1].ToLowerInvariant();
        return CodexToolCall.TryReadInput(request with
        {
            Name = name
        })
            ?? ClaudeToolCall.TryReadInput(request with
            {
                Name = name
            })
            ?? ReadNative(request.Arguments, Path(request.Arguments));
    }

    internal static NativeInput ReadNative(JsonElement args, string path) =>
        new(path, Number(args, "offset"), Number(args, "limit"), args.Str("output_mode"));

    internal static ShellInput ReadShell(JsonElement args, string? command, string? shell, ShellKind? defaultShell = null)
    {
        var commandArg = args.Field("command");
        command ??= args.Str("cmd") is { Length: > 0 } cmd ? cmd : CommandText(commandArg);
        shell ??= args.Str("shell") is { Length: > 0 } named ? named : commandArg.Items().FirstOrDefault().Words();
        return new(command, Shell(shell, defaultShell), Number(args, "max_output_tokens"));
    }

    internal static string Directory(JsonElement args, string fallback) =>
        args.Str("workdir") is { Length: > 0 } dir ? dir : args.Str("cwd") is { Length: > 0 } cwd ? cwd : fallback;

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

    private static ShellKind? Shell(string shell, ShellKind? defaultShell)
    {
        var name = shell.Replace('\\', '/').Split('/')[^1].ToLowerInvariant().Replace(".exe", "");
        if (name is "pwsh" or "powershell" || defaultShell == ShellKind.PowerShell)
            return ShellKind.PowerShell;
        if (name == "cmd")
            return ShellKind.Cmd;
        return name is "bash" or "sh" or "zsh" || defaultShell == ShellKind.Bash ? ShellKind.Bash : null;
    }

    private static string Path(JsonElement args) => args.Str("file_path") is { Length: > 0 } file ? file :
        args.Str("notebook_path") is { Length: > 0 } notebook ? notebook : args.Str("path");

    internal static string CommandText(JsonElement args)
    {
        var parts = args.Items().Select(a => a.Words()).ToArray();
        if (parts.Length == 0)
            return args.Words();
        var index = CommandSwitch(parts);
        return index >= 0 ? string.Join(" ", parts.Skip(index + 1)) : string.Join(" ", parts);
    }

    private static int CommandSwitch(string[] parts) => Array.FindIndex(parts, x => x.ToLowerInvariant() is "-command" or "-c" or "-lc" or "/c");
}

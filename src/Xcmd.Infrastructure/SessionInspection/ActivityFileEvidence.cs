// @implements agent-session-file-actions
using System.Text.Json;
using Xcmd.Core;
using Xcmd.Core.SessionFileActions;

namespace Xcmd.Infrastructure;

internal static class ActivityFileEvidence
{
    internal static void Apply(TraceRecords records, CancellationToken token)
    {
        var ordinals = records.Calls.SelectMany(call => new[] { (call.Start, call.EmissionOrder), (call.End, call.Id) })
            .Distinct().Order().Select((key, index) => (key, index)).ToDictionary(pair => pair.key, pair => pair.index);
        var calls = records.Calls.Select((call, index) => (call, index)).GroupBy(pair => pair.call.Agent);
        foreach (var agent in calls)
        {
            var inputs = agent.Select(pair => Input(pair.call, pair.index, ordinals)).ToArray();
            foreach (var block in new FileActionSession(records.Project).Analyze(inputs, token))
            {
                var files = block.Files.SelectMany(pair => Actions(pair.Key, pair.Value)).ToArray();
                records.Calls[block.Boundary] = records.Calls[block.Boundary] with { Files = files };
            }
        }
    }

    private static FileActionCall Input(TraceCall call, int index, Dictionary<(long, int), int> ordinals)
    {
        var tool = call.RecordType switch
        {
            "Command execution" => "CommandExecution",
            "File change" => "FileChange",
            "Image view" => "ImageView",
            _ => (call.ToolName ?? "").Split('.')[^1]
        };
        var raw = call.Input ?? "";
        var args = TraceJson.Object(raw);
        var output = call.Output ?? "";
        if (tool is "exec_command" or "shell_command" or "apply_patch")
        {
            var envelope = TraceJson.Object(output);
            (output, _) = CodexCommandResult.Read(output, envelope.Field("output").ValueKind == JsonValueKind.String ? envelope : default);
        }
        var command = call.RecordType == "Command execution" ? raw
            : args.Str("cmd") is { Length: > 0 } cmd ? cmd : args.Str("command");
        var path = tool == "ImageView" ? raw
            : args.Str("file_path") is { Length: > 0 } file ? file
            : args.Str("notebook_path") is { Length: > 0 } notebook ? notebook : args.Str("path");
        var input = new FileActionCall(ordinals[(call.Start, call.EmissionOrder)], ordinals[(call.End, call.Id)], index,
            tool, call.WorkingDirectory ?? "")
        {
            Command = command,
            Path = path,
            Output = output,
            Patch = raw,
            Succeeded = !call.Failed,
            Media = call.HasMedia
        };
        return input with { Changes = Changes(input, args) };
    }

    private static IReadOnlyList<FileChange> Changes(FileActionCall call, JsonElement args) => call.Tool switch
    {
        "FileChange" when args.ValueKind == JsonValueKind.Object => args.EnumerateObject()
            .Select(change => new FileChange(change.Name, change.Value.Str("type"), change.Value.Str("move_path"))).ToArray(),
        "apply_patch" => FileActionTranscript.PatchChanges(call, call.Output, !call.Succeeded),
        _ => []
    };

    private static IEnumerable<TraceFile> Actions(string path, FileAction flags)
    {
        if (flags.HasFlag(FileAction.Read)) yield return new(path, "Read");
        if (flags.HasFlag(FileAction.Edit)) yield return new(path, "Edit");
        if (flags.HasFlag(FileAction.Execute)) yield return new(path, "Execute");
    }
}

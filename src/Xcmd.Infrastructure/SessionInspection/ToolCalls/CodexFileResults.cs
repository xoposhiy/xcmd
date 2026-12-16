// @implements agent-session-file-actions
using System.Text.Json;
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionInspection.ToolCalls;

internal sealed class CodexFileResults
{
    private static readonly Regex Running = new("""
        \A(?:Chunk ID: [^\r\n]+\r?\n)?Wall time: [^\r\n]+\r?\nProcess running with session ID (?<session>[\w.-]+)\r?\n(?:Original token count: \d+\r?\n)?(?:Final output|Output):\r?\n?
        """);
    private readonly Dictionary<string, int> processes = [];
    private readonly Dictionary<int, ToolResult> results = [];

    internal ToolResult? For(int line) => results.GetValueOrDefault(line);

    internal void Record(string tool, string input, string output, int line)
    {
        var name = tool.Split('.')[^1];
        if (name is not ("exec_command" or "shell_command" or "write_stdin" or "apply_patch"))
            return;
        var (result, process) = Parse(output);
        switch (name)
        {
            case "apply_patch":
                results[line] = CodexToolCall.PatchResult(result);
                break;
            case "write_stdin":
                AppendProcessResult(input, result);
                break;
            default:
                RecordCommandResult(line, result, process);
                break;
        }
    }

    private void AppendProcessResult(string input, ToolResult result)
    {
        var processId = ProcessId(TraceJson.Object(input));
        if (processId.Length == 0 || !processes.TryGetValue(processId, out var owner))
            return;

        var old = results[owner];
        results[owner] = result with
        {
            Output = old.Output + result.Output,
            Status = result.Status ?? old.Status,
            Truncated = old.Truncated || result.Truncated
        };
        if (result.Status != ToolStatus.Running && result.Status.HasValue)
            processes.Remove(processId);
    }

    private void RecordCommandResult(int line, ToolResult result, string process)
    {
        results[line] = result;
        if (process.Length > 0 && result.Status == ToolStatus.Running)
            processes[process] = line;
    }

    private static (ToolResult Result, string Process) Parse(string text)
    {
        var json = TraceJson.Object(text);
        var envelope = json.Field("output").ValueKind == JsonValueKind.String ? json : default;
        var (output, exit) = CodexCommandResult.Read(text, envelope);
        var running = Running.Match(text);
        var process = running.Success ? running.Groups["session"].Value : ProcessId(json);
        var status = exit.HasValue ? exit == 0 ? ToolStatus.Succeeded : ToolStatus.Failed :
            CodexToolCall.Status(json) ?? (process.Length > 0 ? ToolStatus.Running :
                Regex.IsMatch(output, @"\A(?:Failed to execute command|apply_patch verification failed)\b", RegexOptions.IgnoreCase)
                    ? ToolStatus.Failed : null);
        return (new(running.Success ? text[running.Length..] : output, status, RecordedToolCall.Truncated(json)), process);
    }

    private static string ProcessId(JsonElement args)
    {
        var id = args.Field("session_id");
        if (id.ValueKind == JsonValueKind.Undefined)
            id = args.Field("metadata").Field("session_id");
        return id.ValueKind is JsonValueKind.Number or JsonValueKind.String ? id.ToString() : "";
    }
}

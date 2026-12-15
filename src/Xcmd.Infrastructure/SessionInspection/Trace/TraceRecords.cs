// @implements agent-session-overview

using Xcmd.Core.Sessions;
using Xcmd.Infrastructure.SessionInspection.Json;
using Xcmd.Infrastructure.SessionInspection.ToolCalls;

namespace Xcmd.Infrastructure.SessionInspection.Trace;

internal sealed record PendingTool(string Name, string Input, long Start, string Directory)
{
    internal ResponseKey? Response
    {
        get; init;
    }
    internal int Order
    {
        get; init;
    }
    internal string? JavaScript
    {
        get; init;
    }
    internal string? RecordType
    {
        get; init;
    }
    internal string? Shell
    {
        get; init;
    }
    internal string? Summary
    {
        get; init;
    }
}

// How a tool call ended: the time, the output that the agent received and whether the call failed.
internal sealed record ToolOutcome(long End, string Output, bool Failed);

internal sealed class TranscriptStream(string name)
{
    internal string Name { get; } = name;
    internal int Line
    {
        get; set;
    }
}

internal sealed class TraceRecords(string project)
{
    internal long First { get; private set; } = long.MaxValue;
    internal long Last { get; private set; } = long.MinValue;
    internal List<TraceCall> Calls { get; } = [];
    internal List<TraceCall> PendingCalls { get; } = [];
    internal Dictionary<ResponseKey, ResponseRecord> Responses { get; } = [];
    internal List<SessionDialogue> Dialogue { get; } = [];
    internal Dictionary<Guid, string> Children { get; } = [];
    internal List<SessionContextReset> ContextResets { get; } = [];
    internal HashSet<string> ForkedAgents { get; } = [];
    internal int Skipped
    {
        get; set;
    }
    internal int Unfinished
    {
        get; set;
    }
    internal int MissingAgents
    {
        get; set;
    }
    internal string Project { get; } = project;
    internal Dictionary<string, TranscriptStream> Streams { get; } = [];
    internal string? Model
    {
        get; set;
    }

    internal TranscriptStream ForAgent(string name, string stream) => Streams[name] = new(stream);

    internal void Observe(long at)
    {
        First = Math.Min(First, at);
        Last = Math.Max(Last, at);
    }

    internal SessionTrace Finish(AgentSession session)
    {
        var notes = new List<string>();
        if (Skipped > 0)
            notes.Add($"Skipped {Skipped:N0} unreadable records.");
        if (Unfinished > 0)
            notes.Add($"Awaiting results for {Unfinished:N0} tool calls.");
        if (MissingAgents > 0)
            notes.Add($"Local transcripts unavailable for {MissingAgents:N0} linked agents.");
        return new(First == long.MaxValue ? session.Updated.ToUnixTimeMilliseconds() : First, Last,
            Calls.Concat(PendingCalls),
            TranscriptPath.IsUnixRoot(Project), Responses.Values)
        {
            Note = notes.Count == 0 ? null : string.Join(" ", notes),
            Dialogue = Dialogue,
            ContextResets = ContextResets,
            ForkedAgents = ForkedAgents,
            AgentStreams = Streams.ToDictionary(pair => pair.Key, pair => pair.Value.Name),
            Model = Model
        };
    }

    internal static TraceCall Call(string agent, PendingTool tool, string command, ToolOutcome outcome)
    {
        var title = tool.JavaScript is { } script ? "JavaScript · " + TraceJson.Caption(script)
            : TraceJson.Caption(command.Length == 0 ? tool.Summary ?? tool.Name : command);
        return new(agent, title, Math.Min(tool.Start, outcome.End), outcome.End, [], outcome.Failed,
            FileEvidence(tool, command))
        {
            Input = tool.Input,
            Output = outcome.Output,
            WorkingDirectory = tool.Directory,
            Response = tool.Response,
            EmissionOrder = tool.Order,
            JavaScript = tool.JavaScript,
            Command = IsShellCall(tool) ? command : null,
            ToolName = tool.Name,
            RecordType = tool.RecordType,
            Shell = tool.Shell
        };
    }

    internal void AddPending(string agent, PendingTool tool)
    {
        var command = "";
        if (IsShellCall(tool))
        {
            var args = TraceJson.Object(tool.Input);
            command = args.Str("cmd") is { Length: > 0 } cmd ? cmd : args.Str("command");
        }
        PendingCalls.Add(Call(agent, tool with
        {
            Directory = RecordedToolCall.Directory(TraceJson.Object(tool.Input), tool.Directory)
        }, command, new(tool.Start, "", false)) with
        {
            Completed = false,
            Id = tool.Order
        });
        Unfinished++;
    }

    private static bool IsShellCall(PendingTool tool) => tool.RecordType == "Command execution" ||
        tool.Name.Split('.')[^1] is "exec_command" or "shell_command" or "Bash" or "PowerShell";

    private static string FileEvidence(PendingTool tool, string command)
    {
        var label = command.Length > 0 ? command : tool.Summary ?? "";
        if (label.Length == 0)
        {
            var input = TraceJson.Object(tool.Input);
            var path = input.Str("file_path") is { Length: > 0 } file ? file : input.Str("notebook_path");
            label = path.Length > 0 ? tool.Name + " " + path : tool.Name;
        }
        return tool.Directory.Length > 0 ? label + "\nWorking directory: " + tool.Directory : label;
    }

    internal static bool IsUserText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var line = text.TrimStart();
        return !line.StartsWith("<environment_context>", StringComparison.Ordinal) && !line.StartsWith("<turn_aborted>", StringComparison.Ordinal) &&
            !line.StartsWith("# AGENTS.md instructions", StringComparison.Ordinal) && !line.StartsWith("<local-command-caveat>", StringComparison.Ordinal);
    }
}

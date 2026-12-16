// @implements benchmark-file-action-recognition
using System.Text.Json;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionInspection.ToolCalls;

public sealed record TranscriptToolCall(int Line, int End, ToolCall Call)
{
    public string Id { get; init; } = "";
}
public sealed record FileActionTranscript(IReadOnlyList<TranscriptToolCall> Calls)
{
    public static FileActionTranscript Read(IEnumerable<string> lines)
    {
        var reader = new Reader();
        var line = 0;
        foreach (var raw in lines)
        {
            line++;
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            try
            {
                using var json = JsonDocument.Parse(raw);
                reader.Accept(json.RootElement, line);
            }
            catch (JsonException error)
            {
                throw new InvalidDataException($"Invalid transcript record on line {line}.", error);
            }
        }
        return reader.Finish();
    }

    private sealed class Reader
    {
        private string cwd = "", owner = "";
        private readonly List<TranscriptToolCall> claude = [];
        private readonly List<(string Id, TranscriptToolCall Row)> structured = [], raw = [];
        private readonly Dictionary<string, TranscriptToolCall> pending = [];
        private readonly CodexFileResults results = new();

        internal FileActionTranscript Finish()
        {
            var legacy = raw.ToLookup(pair => pair.Id, pair => pair.Row);
            var structuredIds = structured.Select(pair => pair.Id).Where(id => id.Length > 0).ToHashSet();
            var items = structured.Select(pair => CompleteItem(pair.Row, legacy[pair.Id].FirstOrDefault()));
            var calls = raw.Where(pair => !structuredIds.Contains(pair.Id) && !NestedItem(pair.Row)).Select(pair => Complete(pair.Row));
            var unfinished = pending.Where(pair => !structuredIds.Contains(pair.Key)).Select(pair => pair.Value);
            return new(items.Concat(calls).Concat(claude).Concat(unfinished).OrderBy(row => row.Line).ToArray());
        }

        private bool NestedItem(TranscriptToolCall row) => row.Call.Input is ShellInput or FileChangesInput &&
            structured.Any(pair => pair.Row.Line >= row.Line && pair.Row.Line <= row.End && pair.Row.Call.Input.GetType() == row.Call.Input.GetType());

        private TranscriptToolCall CompleteItem(TranscriptToolCall item, TranscriptToolCall? request)
        {
            if (request == null)
                return item;
            return item with
            {
                Line = request.Line,
                Call = item.Call with
                {
                    Tool = request.Call.Tool,
                    Input = CodexToolCall.MergeInput(item.Call.Input, request.Call.Input),
                    Result = CodexToolCall.MergeResult(item.Call.Result, results.For(request.Line))
                }
            };
        }

        private TranscriptToolCall Complete(TranscriptToolCall row) =>
            results.For(row.Line) is { } result ? row with
            {
                Call = row.Call with
                {
                    Result = result
                }
            } : row;

        internal void Accept(JsonElement row, int line)
        {
            var kind = row.Str("type");
            var payload = row.Field("payload");
            if (kind is "session_meta" or "turn_context")
            {
                if (kind == "session_meta")
                    owner = payload.Str("id");
                if (payload.Str("cwd") is { Length: > 0 } directory)
                    cwd = directory;
            }
            if (owner.Length > 0 && payload.Str("thread_id") is { Length: > 0 } thread && thread != owner)
                return;
            if (payload.Str("type") == "item_completed")
                Structured(payload.Field("item"), line);
            else if (kind == "response_item")
                Raw(payload, line);
            else if (kind is "assistant" or "user" && row.Field("message").ValueKind == JsonValueKind.Object)
                Claude(row, line);
        }

        private void Structured(JsonElement item, int line)
        {
            var type = item.Str("type");
            if (type is "" or "AgentMessage" or "UserMessage" or "Reasoning" or "SubAgentActivity" or "ContextCompaction")
                return;
            var name = type == "McpToolCall" ? item.Str("tool") : type;
            var args = type switch
            {
                "FileChange" => item.Field("changes"),
                "CommandExecution" => item,
                _ => item.Field("arguments")
            };
            var input = RecordedToolCall.Input(new(name, args, type == "ImageView" ? item.Str("path") : args.Words()));
            var status = CodexToolCall.Status(item);
            var output = item.Field("aggregated_output");
            var result = new ToolResult(output.ValueKind == JsonValueKind.String ? output.GetString() : null, status,
                RecordedToolCall.Truncated(item), type == "ImageView" && status == ToolStatus.Succeeded);
            var id = item.Str("id");
            structured.Add((id, new(line, line, new(name, RecordedToolCall.Directory(item, cwd), input, result))
            {
                Id = id
            }));
        }

        private void Raw(JsonElement p, int line)
        {
            var type = p.Str("type");
            var id = p.Str("call_id");
            if (type is "function_call" or "custom_tool_call")
            {
                AddRawRequest(p, line, id);
                requests[line] = p.Str("arguments");
            }
            else if (type is "function_call_output" or "custom_tool_call_output")
                AddRawOutput(p, line, id);
        }

        private void AddRawRequest(JsonElement p, int line, string id)
        {
            var name = p.Str("name");
            var text = p.Str("arguments") is { Length: > 0 } args ? args : p.Str("input");
            var json = TraceJson.Object(text);
            pending[id] = new(line, line, new(name, RecordedToolCall.Directory(json, cwd), RecordedToolCall.Input(new(name, json, text))))
            {
                Id = id
            };
        }

        private void AddRawOutput(JsonElement p, int line, string id)
        {
            if (!pending.Remove(id, out var request))
                return;
            var body = p.Field("output").Words();
            var input = p.Str("input");
            if (input.Length == 0)
                input = requests.GetValueOrDefault(request.Line, "");
            results.Record(request.Call.Tool, input, body, request.Line);
            raw.Add((id, request with
            {
                End = line,
                Call = request.Call with
                {
                    Result = new(body)
                }
            }));
        }

        private readonly Dictionary<int, string> requests = [];

        private void Claude(JsonElement row, int line)
        {
            if (row.Str("cwd") is { Length: > 0 } dir)
                cwd = dir;
            var content = row.Field("message").Field("content");
            var nativeResult = content.Items().Count(part => part.Str("type") == "tool_result") == 1 ? row.Field("toolUseResult") : default;
            foreach (var part in content.Items())
            {
                var type = part.Str("type");
                if (type == "tool_use")
                    AddClaudeRequest(part, line);
                else if (type == "tool_result" && pending.Remove(part.Str("tool_use_id"), out var request))
                    AddClaudeResult(part, line, nativeResult, request);
            }
        }

        private void AddClaudeRequest(JsonElement part, int line)
        {
            var args = part.Field("input");
            var name = part.Str("name");
            var id = part.Str("id");
            pending[id] = new(line, line, new(name, cwd, RecordedToolCall.Input(new(name, args, args.Words()))))
            {
                Id = id
            };
        }

        private void AddClaudeResult(JsonElement part, int line, JsonElement nativeResult, TranscriptToolCall request)
        {
            var result = ClaudeToolCall.ReadResult(part, nativeResult);
            claude.Add(request with
            {
                End = line,
                Call = request.Call with
                {
                    Result = result
                }
            });
        }
    }
}

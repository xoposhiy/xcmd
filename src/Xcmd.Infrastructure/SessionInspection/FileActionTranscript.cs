// @implements inspect-agent-session
using System.Text.Json;
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions;

namespace Xcmd.Infrastructure;

public sealed record FileActionTranscript(string Root, IReadOnlyList<FileActionCall> Calls)
{
    public static FileActionTranscript Read(IEnumerable<string> lines)
    {
        var reader = new Reader();
        var line = 0;
        foreach (var raw in lines)
        {
            line++;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            try { using var json = JsonDocument.Parse(raw); reader.Accept(json.RootElement, line); }
            catch (JsonException error) { throw new InvalidDataException($"Invalid transcript record on line {line}.", error); }
        }
        return reader.Finish();
    }

    private sealed class Reader
    {
        private string root = ".", cwd = ".", owner = "";
        private int boundary, legacyBoundary;
        private readonly List<FileActionCall> completed = [], legacy = [];
        private readonly Dictionary<string, FileActionCall> pending = [];
        private bool structured;
        public FileActionTranscript Finish() => new(root, structured || legacy.Count == 0 ? completed : legacy);

        internal void Accept(JsonElement row, int line)
        {
            var kind = row.Str("type");
            var p = row.Field("payload");
            if (kind is "session_meta" or "turn_context")
            {
                if (p.Str("cwd") is { Length: > 0 } context) cwd = context;
                if (kind == "session_meta") { root = cwd; owner = p.Str("id"); }
            }
            if (owner.Length > 0 && p.Str("thread_id") is { Length: > 0 } thread && thread != owner) return;
            if (p.Str("type") == "item_completed")
            {
                var item = p.Field("item");
                var tool = item.Str("type");
                if (tool is "AgentMessage" or "UserMessage") boundary = line;
                else if (tool is not ("Reasoning" or "SubAgentActivity" or "ContextCompaction"))
                {
                    if (!structured) { legacy.Clear(); pending.Clear(); }
                    structured = true;
                    completed.Add(Call(item, tool, line, boundary));
                }
            }
            else if (kind == "response_item" && !structured) Legacy(p, line);
            else if (kind is "assistant" or "user" && row.Field("message").ValueKind == JsonValueKind.Object)
                Claude(row, line);
        }

        private FileActionCall Call(JsonElement input, string tool, int line, int block)
        {
            var command = input.Field("command");
            var args = command.Items().Select(v => v.ToString()).ToArray();
            var flag = Array.FindIndex(args, v => v.ToLowerInvariant() is "-c" or "-lc" or "/c" or "-command");
            var text = command.ValueKind == JsonValueKind.Array ? flag >= 0 && flag + 1 < args.Length ? args[flag + 1] : string.Join(' ', args) :
                input.Str("command") is { Length: > 0 } cmd ? cmd : input.Str("cmd");
            var changes = input.Field("changes");
            return new(line, line, block, tool, input.Str("workdir") is { Length: > 0 } dir ? dir : input.Str("cwd") is { Length: > 0 } local ? local : cwd)
            {
                Path = input.Str("file_path") is { Length: > 0 } file ? file : input.Str("path") is { Length: > 0 } path ? path : input.Str("notebook_path"),
                Command = text,
                Output = input.Str("aggregated_output") is { Length: > 0 } output ? output : input.Str("output"),
                Succeeded = input.Str("status") is not ("failed" or "declined") && input.Number("exit_code") == 0,
                Changes = changes.ValueKind == JsonValueKind.Object ? changes.EnumerateObject().Select(v => new FileChange(v.Name, v.Value.Str("type"), v.Value.Str("move_path"))).ToArray() : []
            };
        }

        private void Legacy(JsonElement p, int line)
        {
            var type = p.Str("type");
            var key = p.Str("call_id");
            if (type == "message" && p.Str("role") is "user" or "assistant") legacyBoundary = line;
            if (type is "function_call" or "custom_tool_call")
            {
                var call = Call(TraceJson.Object(p.Str("arguments")), p.Str("name").Split('.')[^1], line, legacyBoundary);
                pending[key] = call with { Patch = p.Str("input") };
            }
            else if (type is "function_call_output" or "custom_tool_call_output" && pending.Remove(key, out var call))
            {
                var body = p.Field("output").Words();
                var envelope = TraceJson.Object(body);
                var (output, exit) = CodexCommandResult.Read(body, envelope.Field("output").ValueKind == JsonValueKind.String ? envelope : default);
                var failed = exit.HasValue ? exit != 0 : Regex.IsMatch(output, @"^(failed|error|apply_patch verification failed)", RegexOptions.IgnoreCase);
                legacy.Add(call with { End = line, Output = output, Succeeded = !failed, Changes = PatchChanges(call, output, failed) });
            }
        }

        private static FileChange[] PatchChanges(FileActionCall call, string output, bool failed)
        {
            if (failed || call.Tool != "apply_patch" || !Regex.IsMatch(output, @"^Success\.|successfully", RegexOptions.IgnoreCase)) return [];
            var changes = Regex.Matches(output, @"(?m)^([AMD]) (.+?)\r?$").Select(m => new FileChange(m.Groups[2].Value, m.Groups[1].Value switch
            {
                "A" => "add",
                "D" => "delete",
                _ => "update"
            })).ToList();
            foreach (Match move in Regex.Matches(call.Patch, @"(?m)^\*\*\* Update File: ([^\r\n]+)\r?\n\*\*\* Move to: ([^\r\n]+)"))
            {
                var from = move.Groups[1].Value;
                var to = move.Groups[2].Value;
                changes.RemoveAll(c => c.Path == from || c.Path == to);
                changes.Add(new(from, "update", to));
            }
            return changes.ToArray();
        }

        private void Claude(JsonElement row, int line)
        {
            if (row.Str("cwd") is { Length: > 0 } dir) { cwd = dir; if (root == ".") root = dir; }
            var content = row.Field("message").Field("content");
            var meta = row.Field("isMeta").ValueKind == JsonValueKind.True;
            if (content.ValueKind == JsonValueKind.String && !meta && content.ToString().Trim().Length > 0) boundary = line;
            foreach (var part in content.Items())
            {
                var type = part.Str("type");
                if (type == "text" && !meta && part.Str("text").Trim().Length > 0) boundary = line;
                else if (type == "tool_use") pending[part.Str("id")] = Call(part.Field("input"), part.Str("name"), line, boundary);
                else if (type == "tool_result" && pending.Remove(part.Str("tool_use_id"), out var call))
                {
                    var body = part.Field("content");
                    completed.Add(call with
                    {
                        End = line,
                        Output = body.Words(),
                        Succeeded = part.Field("is_error").ValueKind != JsonValueKind.True,
                        Media = body.Items().Any(p => p.Str("type") is "image" or "document")
                    });
                }
            }
        }
    }
}

// @implements collect-file-action-dataset, benchmark-file-action-recognition
using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Labeling;

namespace Sminer.Transcripts;

/// <summary>
/// Finds the text and confirmed file actions for one recorded tool call.
/// </summary>
public static class TranscriptCalls
{
    private static readonly HashSet<string> InputKeys =
        ["input", "arguments", "command", "cmd", "changes", "action", "patch"];

    private static readonly HashSet<string> OutputKeys =
        ["output", "aggregated_output", "formatted_output", "stdout", "stderr", "result"];

    /// <summary>Returns null until the transcript has a result record for the call.</summary>
    public static CallText? Find(IEnumerable<string> lines, string callId)
    {
        var call = new Collector();
        foreach (var line in lines)
        {
            if (!line.Contains(callId, StringComparison.Ordinal))
                continue;
            JsonNode? record;
            try
            {
                record = JsonNode.Parse(line);
            }
            catch (JsonException) { continue; }
            if (record is JsonObject recordObject)
                Visit(recordObject, callId, call);
        }
        var imagePath = call.ImageReturned && !call.ClaudeResultFailed ? call.RequestedImagePath : null;
        return call.HasResult ? new CallText(call.Input.ToString(), call.Output.ToString(), imagePath, ConfirmedClaudeWrite(call)) : null;
    }

    private static void Visit(JsonObject record, string callId, Collector call)
    {
        if (record["message"]?["content"] is JsonArray blocks)
            VisitClaude(blocks, JsonStrings.Value(record["cwd"]), record["toolUseResult"] as JsonObject, callId, call);
        if (record["payload"] is JsonObject payload)
            VisitCodex(payload, callId, call);
    }

    private static void VisitClaude(JsonArray blocks, string? cwd, JsonObject? result, string callId, Collector call)
    {
        foreach (var block in blocks.OfType<JsonObject>())
        {
            var type = JsonStrings.Value(block["type"]);
            if (type == "tool_use" && JsonStrings.Value(block["id"]) == callId)
                VisitClaudeInput(block, cwd, call);
            else if (type == "tool_result" && JsonStrings.Value(block["tool_use_id"]) == callId)
            {
                JsonStrings.Append(block["content"], call.Output);
                call.HasResult = true;
                call.ClaudeResultFailed |= block["is_error"] is JsonValue error && error.TryGetValue<bool>(out var failed) && failed;
                call.ImageReturned |= block["content"] is JsonArray content && content.OfType<JsonObject>().Any(IsImage);
                call.ClaudeResult ??= result;
            }
        }
    }

    private static void VisitClaudeInput(JsonObject block, string? cwd, Collector call)
    {
        JsonStrings.Append(block["input"], call.Input);
        if (block["input"] is not JsonObject input)
            return;

        var tool = JsonStrings.Value(block["name"]);
        if (tool is not ("Read" or "Edit" or "Write") || ResolvePath(JsonStrings.Value(input["file_path"]), cwd) is not { } path)
            return;

        if (tool == "Read" && input["offset"] == null && input["limit"] == null)
            call.RequestedImagePath = path;
        if (tool is "Edit" or "Write")
            call.RequestedWrite = new(path, cwd, tool == "Edit" ? FileAction.WritePart : FileAction.WriteFull);
    }

    private static ConfirmedWrite? ConfirmedClaudeWrite(Collector call)
    {
        if (call.ClaudeResultFailed || call.RequestedWrite is not { } request || call.ClaudeResult is not { } result ||
            !string.Equals(request.Path, ResolvePath(JsonStrings.Value(result["filePath"]), request.WorkingDirectory), StringComparison.OrdinalIgnoreCase))
            return null;

        var confirmed = request.Action == FileAction.WritePart
            ? JsonStrings.Value(result["oldString"]) is { } oldText && JsonStrings.Value(result["newString"]) is { } newText && oldText != newText
            : JsonStrings.Value(result["type"]) is "create" or "update" && JsonStrings.Value(result["content"]) is not null;
        return confirmed ? new ConfirmedWrite(request.Path, request.Action) : null;
    }

    private static bool IsImage(JsonObject block) =>
        JsonStrings.Value(block["type"]) == "image" && block["source"] is JsonObject source &&
        JsonStrings.Value(source["type"]) == "base64" &&
        JsonStrings.Value(source["media_type"])?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true &&
        JsonStrings.Value(source["data"]) is { } data && Base64.IsValid(data, out var length) && length > 0;

    private static string? ResolvePath(string? path, string? cwd)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        try
        {
            if (Path.IsPathFullyQualified(path))
                return Path.GetFullPath(path);
            if (cwd != null && !Path.IsPathRooted(path) && Path.IsPathFullyQualified(cwd))
                return Path.GetFullPath(path, cwd);
        }
        catch (ArgumentException) { }
        return null;
    }

    private static void VisitCodex(JsonObject payload, string callId, Collector call)
    {
        if (JsonStrings.Value(payload["call_id"]) == callId || JsonStrings.Value(payload["id"]) == callId)
            VisitCodexItem(payload, call);
        if (payload["item"] is JsonObject item && JsonStrings.Value(item["id"]) == callId)
            VisitCodexItem(item, call);
    }

    private static void VisitCodexItem(JsonObject item, Collector call)
    {
        var type = JsonStrings.Value(item["type"]) ?? "";
        if (type.EndsWith("_output", StringComparison.Ordinal) || type.EndsWith("_end", StringComparison.Ordinal))
            call.HasResult = true;

        foreach (var (key, value) in item)
        {
            if (InputKeys.Contains(key))
                JsonStrings.Append(value, call.Input);
            else if (OutputKeys.Contains(key))
            {
                JsonStrings.Append(value, call.Output);
                call.HasResult = true;
            }
        }
    }

    private sealed class Collector
    {
        public StringBuilder Input { get; } = new();
        public StringBuilder Output { get; } = new();
        public bool HasResult
        {
            get; set;
        }
        public string? RequestedImagePath
        {
            get; set;
        }
        public ClaudeWriteRequest? RequestedWrite
        {
            get; set;
        }
        public JsonObject? ClaudeResult
        {
            get; set;
        }
        public bool ImageReturned
        {
            get; set;
        }
        public bool ClaudeResultFailed
        {
            get; set;
        }
    }

    private sealed record ClaudeWriteRequest(string Path, string? WorkingDirectory, FileAction Action);
}

// @tests collect-file-action-dataset
using System.Text.Json.Nodes;
using Sminer.Labeling;

namespace Sminer.Tests.Infrastructure;

/// <summary>Builders for candidates, call texts, and transcript lines.</summary>
public static class Calls
{
    public const string Repo = @"C:\repo";

    public static string InRepo(string relative) => Path.Combine(Repo, relative);

    public static string Lines(params string[] lines) => string.Join("\n", lines);

    public static readonly string ReadmeText = Lines(
        "# Project readme",
        "",
        "This project collects labeled tool calls.",
        "Run the collector with administrator rights.",
        "The review app shows random calls.",
        "}");

    public static CallText Call(string input = "", string output = "") => new(input, output);

    public static Candidate Accessed(string path, string? content, AccessKind accesses = AccessKind.Open | AccessKind.Read) =>
        new(path, accesses, Mentioned: false, content);

    public static Candidate Written(string path, string? content, AccessKind accesses = AccessKind.Open | AccessKind.Write) =>
        new(path, accesses, Mentioned: true, content);

    /// <summary>Two source files with the same header lines and different bodies.</summary>
    public static readonly string ParserText = Lines(
        "// @implements file-actions",
        "using System.Text.RegularExpressions;",
        "",
        "namespace Repo.FileActions;",
        "",
        "internal sealed class Parser",
        "{",
        "    internal static string[] Split(string command) => command.Split(' ');",
        "    internal static bool IsQuoted(string word) => word.StartsWith('\"');",
        "    private static readonly Regex Space = new(@\"\\s+\");",
        "}");

    public static readonly string ReaderText = Lines(
        "// @implements file-actions",
        "using System.Text.RegularExpressions;",
        "",
        "namespace Repo.FileActions;",
        "",
        "internal sealed class Reader",
        "{",
        "    internal static string Read(string path) => File.ReadAllText(path);",
        "    internal static bool IsEmpty(string text) => text.Length == 0;",
        "    private static readonly Regex Line = new(@\"\\n\");",
        "}");

    public static Candidate Mentioned(string path, string? content, AccessKind accesses = AccessKind.None) =>
        new(path, accesses, Mentioned: true, content);

    public static string WithLineNumbers(string text) =>
        string.Join("\n", text.Split('\n').Select((line, index) => $"{index + 1,6}\t{line}"));

    public static (string Path, string? Action)[] Summary(IEnumerable<FileLabel> labels) =>
        [.. labels.Select(label => (label.Path, label.Action?.Name()))];

    public static string ClaudeToolUse(string id, string command) => new JsonObject
    {
        ["type"] = "assistant",
        ["cwd"] = Repo,
        ["message"] = new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = new JsonArray(new JsonObject
            {
                ["type"] = "tool_use",
                ["id"] = id,
                ["name"] = "Bash",
                ["input"] = new JsonObject { ["command"] = command },
            }),
        },
    }.ToJsonString();

    public static string ClaudeToolResult(string id, string content) => new JsonObject
    {
        ["type"] = "user",
        ["cwd"] = Repo,
        ["toolUseResult"] = new JsonObject { ["stdout"] = "NOT VISIBLE TO THE AGENT", ["originalFile"] = "NOT VISIBLE" },
        ["message"] = new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject
            {
                ["type"] = "tool_result",
                ["tool_use_id"] = id,
                ["content"] = content,
            }),
        },
    }.ToJsonString();

    public static string[] ClaudeNativeWrite(string tool, string result, bool failed = false) =>
    [
        $$$"""
        {"type":"assistant","cwd":"C:/repo","message":{"content":[{"type":"tool_use","id":"toolu_1","name":"{{{tool}}}","input":{"file_path":"notes.txt"}}]}}
        """,
        $$$"""
        {"type":"user","toolUseResult":{{{result}}},"message":{"content":[{"type":"tool_result","tool_use_id":"toolu_1","is_error":{{{(failed ? "true" : "false")}}},"content":"File operation finished."}]}}
        """,
    ];

    public static string CodexFunctionCall(string callId, string command) => new JsonObject
    {
        ["type"] = "response_item",
        ["payload"] = new JsonObject
        {
            ["type"] = "function_call",
            ["name"] = "shell_command",
            ["call_id"] = callId,
            ["arguments"] = new JsonObject { ["command"] = command, ["workdir"] = Repo }.ToJsonString(),
        },
    }.ToJsonString();

    public static string CodexFunctionOutput(string callId, string output) => new JsonObject
    {
        ["type"] = "response_item",
        ["payload"] = new JsonObject
        {
            ["type"] = "function_call_output",
            ["call_id"] = callId,
            ["output"] = new JsonArray(
                new JsonObject { ["type"] = "input_text", ["text"] = "Script completed\nOutput:\n" },
                new JsonObject { ["type"] = "input_text", ["text"] = new JsonObject { ["exit_code"] = 0, ["output"] = output }.ToJsonString() }),
        },
    }.ToJsonString();

    public static string CodexCommandCompleted(string itemId, string command, string output) => new JsonObject
    {
        ["type"] = "event_msg",
        ["payload"] = new JsonObject
        {
            ["type"] = "item_completed",
            ["item"] = new JsonObject
            {
                ["type"] = "CommandExecution",
                ["id"] = itemId,
                ["command"] = new JsonArray("pwsh.exe", "-Command", command),
                ["cwd"] = "file:///C:/repo",
                ["aggregated_output"] = output,
            },
        },
    }.ToJsonString();
}

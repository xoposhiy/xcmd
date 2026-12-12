// @tests collect-file-action-dataset
using System.Text.Json.Nodes;
using Sminer.Dataset;
using Sminer.Labeling;
using Sminer.Relabeling;
using Sminer.Tests.Infrastructure;
using static Sminer.Tests.Infrastructure.Calls;

namespace Sminer.Tests;

public sealed class RelabelTests
{
    [Fact]
    public void A_relative_suffix_recovers_a_read_from_a_saved_etw_snapshot()
    {
        using var directory = new TemporaryDirectory();
        var store = new DatasetStore(directory.Root, AgentHomes.Current());
        const string path = @"C:\games\race-game\.vscode\settings.json";
        const string content = "\"editor.tabSize\": 4";
        directory.File("sessions/call.jsonl", Lines(
            ClaudeToolUse("call", "cat race-game/.vscode/settings.json"),
            ClaudeToolResult("call", content)));
        store.AppendCall(new JsonObject
        {
            ["callId"] = "call",
            ["cwd"] = @"C:\games\race-game",
            ["transcript"] = "sessions/call.jsonl",
            ["labels"] = new JsonArray(),
            ["candidates"] = CallRecords.Candidates([new(path, AccessKind.Open, false, content)], store.SaveSnapshot),
        });

        Assert.Equal(0, RelabelCommand.Run(directory.Root));

        var row = JsonNode.Parse(File.ReadAllText(Assert.Single(Directory.GetFiles(store.CallsDirectory))))!;
        var label = Assert.Single(row["labels"]!.AsArray())!;
        Assert.Equal(path, label["path"]!.GetValue<string>());
        Assert.Equal("Read.Full", label["action"]!.GetValue<string>());
        Assert.True(label["mentioned"]!.GetValue<bool>());
    }

    [Fact]
    public void A_saved_mention_of_an_accessed_file_that_the_transcript_does_not_name_is_dropped()
    {
        using var directory = new TemporaryDirectory();
        var store = new DatasetStore(directory.Root, AgentHomes.Current());
        const string sharp = @"C:\runtime\node_modules\sharp\README.md";
        const string semver = @"C:\runtime\node_modules\semver\README.md";
        directory.File("sessions/call.jsonl", Lines(
            ClaudeToolUse("call", "node check.js"),
            ClaudeToolResult("call", "see README.md")));
        store.AppendCall(new JsonObject
        {
            ["callId"] = "call",
            ["cwd"] = @"C:\work",
            ["transcript"] = "sessions/call.jsonl",
            ["labels"] = new JsonArray(),
            ["candidates"] = CallRecords.Candidates(
                [new(sharp, AccessKind.Open, true, "# sharp"), new(semver, AccessKind.Open, true, "# semver")], store.SaveSnapshot),
        });

        Assert.Equal(0, RelabelCommand.Run(directory.Root));

        var row = JsonNode.Parse(File.ReadAllText(Assert.Single(Directory.GetFiles(store.CallsDirectory))))!;
        Assert.Empty(row["labels"]!.AsArray());
    }
}

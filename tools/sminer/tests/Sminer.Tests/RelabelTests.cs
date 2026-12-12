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
}

// @tests benchmark-file-action-recognition
using System.Text.Json.Nodes;
using Sminer.Benchmark;

namespace Sminer.Tests.Infrastructure;

internal sealed class BenchmarkFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();
    private readonly string labels;
    private readonly string transcript;

    public BenchmarkFixture(string expectedWrite = "Write.Full")
    {
        labels = directory.File("calls/day.jsonl", $$"""
            {"agent":"Claude","sessionId":"session","callId":"write","tool":"Write","transcript":"sessions/session.jsonl","labels":[{"path":"C:/repo/a.md","action":"{{expectedWrite}}"}]}
            {"agent":"Claude","sessionId":"session","callId":"edit","tool":"Edit","transcript":"sessions/session.jsonl","labels":[{"path":"C:/repo/a.md","action":"Write.Part"}]}
            """ + "\n");
        transcript = directory.File("sessions/session.jsonl", """
            {"type":"assistant","cwd":"C:/repo","message":{"content":[{"type":"tool_use","id":"write","name":"Write","input":{"file_path":"C:/repo/a.md","content":"a"}}]}}
            {"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"write","is_error":false,"content":"Written"}]}}
            """ + "\n");
    }

    public void AppendCall()
    {
        File.AppendAllText(labels, """
            {"agent":"Claude","sessionId":"session","callId":"other","tool":"Read","transcript":"sessions/session.jsonl","labels":[]}
            """ + "\n");
        File.AppendAllText(transcript, """
            {"type":"assistant","cwd":"C:/repo","message":{"content":[{"type":"tool_use","id":"edit","name":"Edit","input":{"file_path":"C:/repo/a.md"}}]}}
            {"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"edit","is_error":false,"content":"Edited"}]}}
            {"type":
            """);
    }

    public void RelabelWrite()
    {
        var rows = File.ReadAllText(labels).Replace("Write.Full", "Write.Part", StringComparison.Ordinal);
        File.WriteAllText(labels, rows);
    }

    public BenchmarkRun Run(string name, string? snapshot = null, string? callsFrom = null)
    {
        var output = directory.Path(name);
        using var console = new StringWriter();
        Assert.Equal(0, BenchmarkCommand.Run(new BenchmarkRequest(directory.Root, output, snapshot, callsFrom), console));
        return new BenchmarkRun(Assert.Single(Directory.GetDirectories(output)), console.ToString());
    }

    public string Differences(BenchmarkRun run, params string[] filters)
    {
        using var console = new StringWriter();
        Assert.Equal(0, DifferencesCommand.Run(directory.Root, ["--run", run.Directory, .. filters], console));
        return console.ToString();
    }

    public void Dispose() => directory.Dispose();
}

internal sealed class BenchmarkRun(string directory, string console)
{
    public string Directory => directory;
    public string Console => console;
    public string Summary => Path.Combine(directory, "summary.json");
    public string[] Predictions => File.ReadAllLines(Path.Combine(directory, "predictions.jsonl"));
    public string[] Calls => File.ReadAllLines(Path.Combine(directory, "calls.jsonl"));

    public int Count(string key) => JsonNode.Parse(File.ReadAllText(Summary))!["counts"]![key]!.GetValue<int>();

    public string ActionFor(string id) => Predictions.Select(line => JsonNode.Parse(line)!)
        .Single(row => row["callId"]!.GetValue<string>() == id)["files"]![0]!["action"]!.GetValue<string>();
}

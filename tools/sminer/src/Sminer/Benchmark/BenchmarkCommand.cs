// @implements benchmark-file-action-recognition
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Dataset;
using Sminer.Review;
using Xcmd.Core.SessionFileActions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.ToolCalls;

namespace Sminer.Benchmark;

public static class BenchmarkCommand
{
    private sealed record Prediction(string Agent, string SessionId, string CallId, FilePrediction[] Files);

    private static readonly JsonSerializerOptions Json = new(DatasetStore.Json)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static int Run(string dataset, string outputRoot, string? snapshot, string? callsFrom, TextWriter? console = null)
    {
        if (snapshot != null && callsFrom != null)
        {
            Console.Error.WriteLine("Choose either --snapshot or --calls-from.");
            return 2;
        }
        try
        {
            RunBenchmark(dataset, outputRoot, snapshot ?? callsFrom, callsFrom != null, console ?? Console.Out);
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"Benchmark failed: {error.Message}");
            return 1;
        }
    }

    private static void RunBenchmark(string dataset, string outputRoot, string? summary, bool refreshTranscripts, TextWriter console)
    {
        var started = DateTime.UtcNow;
        var root = Path.GetFullPath(dataset);
        var inputs = new BenchmarkInputs(root,
            summary == null ? null : BenchmarkInputs.SavedFiles(JsonNode.Parse(File.ReadAllText(summary))), refreshTranscripts);
        var (references, duplicates) = inputs.ReadCalls();
        if (references.Count == 0)
            throw new InvalidDataException($"No labeled tool calls found in {Path.Combine(root, "calls")}.");

        var predictions = new List<Prediction>();
        var scored = new List<ScoredCall>();
        var unmatched = new List<object>();
        foreach (var group in references.Values.GroupBy(call => call.Transcript))
        {
            var data = inputs.Read(group.Key, transcript: true);
            var calls = data == null ? null : FileActionTranscript.Read(BenchmarkInputs.Lines(data)).Calls.ToLookup(call => call.Id);
            foreach (var call in group)
            {
                if (calls?[call.Key.Call].FirstOrDefault() is not { } found)
                {
                    unmatched.Add(new
                    {
                        call.Key,
                        call.Tool,
                        call.Transcript,
                        Reason = data == null ? "Transcript copy unavailable" : "Tool call ID absent from recognized transcript calls"
                    });
                    continue;
                }

                var files = FileActionRecognizer.Recognize(found.Call).Select(file => new FilePrediction(file.Path, Label(file.Action))).ToArray();
                predictions.Add(new(call.Key.Agent, call.Key.Session, call.Key.Call, files));
                scored.Add(new(call.Key.Agent, call.Tool, ReviewPredictions.Compare(call.Source, files)));
            }
        }

        var output = Path.GetFullPath(Path.Combine(outputRoot, $"{started:yyyyMMdd-HHmmss-fffffff}-{Environment.ProcessId}"));
        Directory.CreateDirectory(output);
        using (var writer = File.CreateText(Path.Combine(output, ReviewRun.PredictionsName)))
            foreach (var prediction in predictions)
                writer.WriteLine(JsonSerializer.Serialize(prediction, Json));
        using (var writer = File.CreateText(Path.Combine(output, ReviewRun.CallsName)))
            foreach (var call in references.Values)
                writer.WriteLine(call.Source.ToJsonString(DatasetStore.Json));

        var overall = BenchmarkReport.Scores(scored);
        var report = new
        {
            StartedUtc = started,
            Dataset = root,
            Counts = new
            {
                DatasetCalls = references.Count,
                ScoredCalls = scored.Count,
                UnmatchedCalls = unmatched.Count,
                DuplicateRows = duplicates.Count
            },
            Overall = overall,
            ByAgent = BenchmarkReport.Breakdown(scored, call => call.Agent),
            ByTool = BenchmarkReport.Breakdown(scored, call => call.Tool),
            Confusion = BenchmarkReport.Confusion(scored),
            Inputs = inputs.Files,
            Unmatched = unmatched,
            Duplicates = duplicates
        };
        var reportJson = new JsonSerializerOptions(Json) { WriteIndented = true };
        var summaryFile = Path.Combine(output, ReviewRun.SummaryName);
        File.WriteAllText(summaryFile + ".tmp", JsonSerializer.Serialize(report, reportJson) + Environment.NewLine);
        File.Move(summaryFile + ".tmp", summaryFile);
        console.WriteLine($"{scored.Count}/{references.Count} calls scored. {unmatched.Count} calls could not be matched.");
        BenchmarkReport.Print(overall, console);
        console.WriteLine(output);
    }

    private static string? Label(FileAction? action) => action switch
    {
        FileAction.ReadFull => "Read.Full",
        FileAction.ReadPart => "Read.Part",
        FileAction.WriteFull => "Write.Full",
        FileAction.WritePart => "Write.Part",
        null => null,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
    };
}

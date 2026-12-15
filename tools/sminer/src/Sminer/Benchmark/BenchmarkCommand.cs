// @implements benchmark-file-action-recognition
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Dataset;
using Xcmd.Core.SessionFileActions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.ToolCalls;

namespace Sminer.Benchmark;

/// <param name="Snapshot">A saved benchmark summary whose inputs are read again unchanged.</param>
/// <param name="CallsFrom">A saved benchmark summary whose calls are scored against the current transcripts.</param>
public sealed record BenchmarkRequest(string Dataset, string OutputRoot, string? Snapshot = null, string? CallsFrom = null);

public static class BenchmarkCommand
{
    private sealed record Prediction(string Agent, string SessionId, string CallId, FilePrediction[] Files);

    private sealed class Scoring
    {
        public List<Prediction> Predictions { get; } = [];
        public List<ScoredCall> Scored { get; } = [];
        public List<object> Unmatched { get; } = [];

        public void Score(BenchmarkCall call, ToolCall found)
        {
            var files = FileActionRecognizer.Recognize(found).Select(file => new FilePrediction(file.Path, Label(file.Action))).ToArray();
            Predictions.Add(new(call.Key.Agent, call.Key.Session, call.Key.Call, files));
            Scored.Add(new(call.Key.Agent, call.Tool, RecognizerScoring.Compare(call.Source, files)));
        }

        public object Counts(int datasetCalls, int duplicateRows) => new
        {
            DatasetCalls = datasetCalls,
            ScoredCalls = Scored.Count,
            UnmatchedCalls = Unmatched.Count,
            DuplicateRows = duplicateRows
        };

        public void Skip(BenchmarkCall call, string reason) => Unmatched.Add(new
        {
            call.Key,
            call.Tool,
            call.Transcript,
            Reason = reason
        });
    }

    private static readonly JsonSerializerOptions Json = new(DatasetStore.Json)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static int Run(BenchmarkRequest request, TextWriter? console = null)
    {
        if (request.Snapshot != null && request.CallsFrom != null)
        {
            Console.Error.WriteLine("Choose either --snapshot or --calls-from.");
            return 2;
        }
        try
        {
            RunBenchmark(request, console ?? Console.Out);
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"Benchmark failed: {error.Message}");
            return 1;
        }
    }

    private static void RunBenchmark(BenchmarkRequest request, TextWriter console)
    {
        var started = DateTime.UtcNow;
        var root = Path.GetFullPath(request.Dataset);
        var inputs = OpenInputs(request, root);
        var (references, duplicates) = ReadCalls(inputs, root);
        var scoring = Score(inputs, references.Values);
        var output = CreateRunDirectory(request.OutputRoot, started);
        WriteCallFiles(output, scoring, references.Values);
        var overall = BenchmarkReport.Scores(scoring.Scored);
        WriteSummary(Path.Combine(output, BenchmarkRunFiles.Summary), new
        {
            StartedUtc = started,
            Dataset = root,
            Counts = scoring.Counts(datasetCalls: references.Count, duplicateRows: duplicates.Count),
            Overall = overall,
            ByAgent = BenchmarkReport.Breakdown(scoring.Scored, call => call.Agent),
            ByTool = BenchmarkReport.Breakdown(scoring.Scored, call => call.Tool),
            Confusion = BenchmarkReport.Confusion(scoring.Scored),
            Inputs = inputs.Files,
            scoring.Unmatched,
            Duplicates = duplicates
        });
        console.WriteLine($"{scoring.Scored.Count}/{references.Count} calls scored. {scoring.Unmatched.Count} calls could not be matched.");
        BenchmarkReport.Print(overall, console);
        console.WriteLine(output);
    }

    private static (Dictionary<CallKey, BenchmarkCall> Calls, List<CallKey> Duplicates) ReadCalls(BenchmarkInputs inputs, string root)
    {
        var calls = inputs.ReadCalls();
        if (calls.Calls.Count == 0)
            throw new InvalidDataException($"No labeled tool calls found in {Path.Combine(root, "calls")}.");
        return calls;
    }

    private static string CreateRunDirectory(string outputRoot, DateTime started)
    {
        var output = Path.GetFullPath(Path.Combine(outputRoot, $"{started:yyyyMMdd-HHmmss-fffffff}-{Environment.ProcessId}"));
        Directory.CreateDirectory(output);
        return output;
    }

    private static BenchmarkInputs OpenInputs(BenchmarkRequest request, string root)
    {
        var summary = request.Snapshot ?? request.CallsFrom;
        var saved = summary == null ? null : BenchmarkInputs.SavedFiles(JsonNode.Parse(File.ReadAllText(summary)));
        return new BenchmarkInputs(root, saved, refreshTranscripts: request.CallsFrom != null);
    }

    private static void WriteCallFiles(string output, Scoring scoring, IEnumerable<BenchmarkCall> references)
    {
        WriteLines(Path.Combine(output, BenchmarkRunFiles.Predictions), scoring.Predictions.Select(prediction => JsonSerializer.Serialize(prediction, Json)));
        WriteLines(Path.Combine(output, BenchmarkRunFiles.Calls), references.Select(call => call.Source.ToJsonString(DatasetStore.Json)));
    }

    private static Scoring Score(BenchmarkInputs inputs, IEnumerable<BenchmarkCall> references)
    {
        var scoring = new Scoring();
        foreach (var group in references.GroupBy(call => call.Transcript))
        {
            var data = inputs.Read(group.Key, transcript: true);
            var calls = data == null ? null : FileActionTranscript.Read(BenchmarkInputs.Lines(data)).Calls.ToLookup(call => call.Id);
            foreach (var call in group)
            {
                if (calls?[call.Key.Call].FirstOrDefault() is { } found)
                    scoring.Score(call, found.Call);
                else
                    scoring.Skip(call, data == null ? "Transcript copy unavailable" : "Tool call ID absent from recognized transcript calls");
            }
        }
        return scoring;
    }

    private static void WriteLines(string path, IEnumerable<string> lines)
    {
        using var writer = File.CreateText(path);
        foreach (var line in lines)
            writer.WriteLine(line);
    }

    private static void WriteSummary(string path, object report)
    {
        var reportJson = new JsonSerializerOptions(Json) { WriteIndented = true };
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(report, reportJson) + Environment.NewLine);
        File.Move(path + ".tmp", path);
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

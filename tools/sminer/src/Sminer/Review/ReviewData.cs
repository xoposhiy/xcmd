// @implements benchmark-file-action-recognition
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Benchmark;
using Sminer.Dataset;
using Sminer.Labeling;
using Sminer.Transcripts;

namespace Sminer.Review;

/// <summary>The labeled calls of a dataset and the recognizer predictions, loaded into memory for the review app.</summary>
internal sealed class ReviewData(ReviewRun run)
{
    private sealed record ReviewCall(JsonObject Source, bool Compared, ComparedPath[] Paths);

    private ReviewCall[] calls = [];
    private Dictionary<string, GitState> gitStates = [];
    private bool summaryOnly;

    public ReviewRun Run => run;

    public int Count => calls.Length;

    public void Load()
    {
        try
        {
            var predictions = ReviewPredictions.Read(ReadLines(run.PredictionsFile).Select(Parse).OfType<JsonObject>());
            calls = ReadCalls().Select(call => CallKey.From(call) is { } key && predictions.TryGetValue(key, out var predicted)
                    ? new ReviewCall(call, true, ReviewPredictions.Compare(call, predicted))
                    : new ReviewCall(call, false, ReviewPredictions.DatasetOnly(call)))
                .ToArray();
        }
        catch (Exception error) when (run.Summary != null && SavedInputUnavailable(error))
        {
            summaryOnly = true;
            return;
        }
        // A path without a recorded git state uses its current state.
        gitStates = GitStatus.Classify(calls.SelectMany(call => call.Paths
            .Where(path => StoredGitState(path, call) == null).Select(path => path.Path)));
    }

    /// <summary>All calls with their scored paths, without the call text.</summary>
    public JsonObject Comparison() => new()
    {
        ["run"] = run.Id,
        ["predictionsFile"] = run.PredictionsFile,
        ["predictionsFound"] = File.Exists(run.PredictionsFile),
        ["savedSummary"] = summaryOnly ? run.Summary!.DeepClone() : null,
        ["calls"] = new JsonArray([.. calls.Select(call => (JsonNode)new JsonObject
        {
            ["agent"] = Text(call.Source["agent"]),
            ["sessionId"] = Text(call.Source["sessionId"]),
            ["callId"] = Text(call.Source["callId"]),
            ["tool"] = Text(call.Source["tool"]),
            ["started"] = Text(call.Source["started"]),
            ["compared"] = call.Compared,
            ["paths"] = new JsonArray([.. call.Paths.Select(path => (JsonNode)Scored(path, call))]),
        })]),
    };

    /// <summary>One call with its labels, scored paths, and the call input and output from the session copy.</summary>
    public JsonObject? Details(CallKey key)
    {
        if (calls.FirstOrDefault(call => CallKey.From(call.Source) == key) is not { } call)
            return null;
        var source = call.Source;
        var text = TextFor(source, key.Call);
        var details = (JsonObject)source.DeepClone();
        details["input"] = text?.Input ?? (run.Summary == null
            ? "(the session copy has no record of this call yet)" : "(the saved transcript for this call is unavailable)");
        details["output"] = text?.Output ?? "";
        details["compared"] = call.Compared;
        details["paths"] = new JsonArray([.. call.Paths.Select(path => (JsonNode)Scored(path, call))]);
        return details;
    }

    private IEnumerable<JsonObject> ReadCalls()
    {
        if (run.Summary != null)
        {
            var savedCalls = Path.Combine(Path.GetDirectoryName(run.PredictionsFile)!, ReviewRun.CallsName);
            return File.Exists(savedCalls)
                ? BenchmarkInputs.Rows(File.ReadAllBytes(savedCalls))
                : SavedInputs().ReadCalls().Calls.Values.Select(call => call.Source);
        }
        var directory = Path.Combine(run.Dataset, "calls");
        IEnumerable<string> files = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.jsonl").Order() : [];
        return files.SelectMany(ReadLines).Select(Parse).OfType<JsonObject>();
    }

    private CallText? TextFor(JsonObject source, string callId)
    {
        if (Text(source["transcript"]) is not { Length: > 0 } transcript)
            return null;
        if (run.Summary == null)
            return TranscriptCalls.Find(ReadLines(Path.Combine(run.Dataset, transcript)), callId);
        try
        {
            return SavedInputs().Read(transcript, transcript: true) is { } bytes
                ? TranscriptCalls.Find(BenchmarkInputs.Lines(bytes), callId) : null;
        }
        catch (Exception error) when (SavedInputUnavailable(error))
        {
            return null;
        }
    }

    private BenchmarkInputs SavedInputs() => new(run.Dataset, BenchmarkInputs.SavedFiles(run.Summary), refreshTranscripts: false);

    private static bool SavedInputUnavailable(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException;

    private JsonObject Scored(ComparedPath path, ReviewCall call) => new()
    {
        ["path"] = path.Path,
        ["extension"] = ReviewPredictions.Extension(path.Path),
        ["size"] = path.Size,
        ["git"] = StoredGitState(path, call) ?? (gitStates.TryGetValue(path.Path, out var state) ? state.Name() : null),
        ["dataset"] = Strings(path.Dataset),
        ["recognizer"] = call.Compared ? Strings(path.Recognizer) : null,
        ["labelIndexes"] = new JsonArray([.. path.LabelIndexes.Select(index => (JsonNode)index)]),
        ["outcomes"] = call.Compared
            ? new JsonArray([.. path.Outcomes().Select(outcome => (JsonNode)new JsonObject
            {
                ["level"] = outcome.Level.ToString().ToLowerInvariant(),
                ["value"] = outcome.Value,
                ["result"] = ResultName(outcome.Result),
            })])
            : new JsonArray(),
        ["confusion"] = call.Compared && path.Confusion() is var confusion ? new JsonObject
        {
            ["reference"] = confusion.Reference,
            ["predicted"] = confusion.Predicted,
            ["coarseReference"] = confusion.CoarseReference,
            ["coarsePredicted"] = confusion.CoarsePredicted,
            ["result"] = ResultName(confusion.Result),
        } : null,
    };

    private static string? StoredGitState(ComparedPath path, ReviewCall call)
    {
        var labels = Labels(call.Source).ToList();
        return path.LabelIndexes.Select(index => Text(labels[index]["git"])).FirstOrDefault(state => state != null);
    }

    private static string ResultName(ScoreResult result) => result switch
    {
        ScoreResult.FullAsPart => "full-as-part",
        ScoreResult.EmptyRead => "empty-read",
        _ => result.ToString().ToLowerInvariant(),
    };

    public static IEnumerable<JsonObject> Labels(JsonObject call) =>
        (call["labels"] as JsonArray ?? []).OfType<JsonObject>();

    private static string? Text(JsonNode? node) => JsonStrings.Value(node);

    private static JsonArray Strings(IEnumerable<string?> values) =>
        new([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]);

    private static JsonObject? Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        try
        {
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<string> ReadLines(string file)
    {
        if (!File.Exists(file))
            return [];
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n');
    }
}

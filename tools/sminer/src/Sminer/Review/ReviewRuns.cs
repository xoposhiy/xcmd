// @implements benchmark-file-action-recognition
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Transcripts;

namespace Sminer.Review;

internal sealed record ReviewRun(string Id, string Dataset, string PredictionsFile, DateTimeOffset? StartedUtc, JsonObject? Summary)
{
    public const string PredictionsName = "predictions.jsonl";
    public const string CallsName = "calls.jsonl";
    public const string SummaryName = "summary.json";
}

internal sealed class ReviewRuns(string root, string dataset, string? predictionsFile)
{
    private const string StandaloneId = "@file";
    private readonly string datasetPath = Path.GetFullPath(dataset);
    private readonly string? configuredFile = predictionsFile == null ? null : Path.GetFullPath(predictionsFile);
    private readonly Lock gate = new();
    private ReviewData? current;

    public IReadOnlyList<ReviewRun> List()
    {
        var saved = Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Select(ReadRun).OfType<ReviewRun>()
                .OrderByDescending(run => run.StartedUtc).ThenByDescending(run => run.Id, StringComparer.Ordinal).ToList()
            : [];
        var file = configuredFile ?? Path.Combine(datasetPath, ReviewRun.PredictionsName);
        if (!saved.Any(run => SameFile(run.PredictionsFile, file)) && (configuredFile != null || File.Exists(file) || saved.Count == 0))
            saved.Add(new(StandaloneId, datasetPath, file, null, null));
        return saved;
    }

    public ReviewData? Open(string? id, bool reload = false)
    {
        lock (gate)
        {
            if (!reload && current != null && id == current.Run.Id)
                return current;
            var runs = List();
            var run = id == null ? Default(runs) : runs.FirstOrDefault(run => run.Id == id);
            if (run == null)
                return null;
            if (!reload && current?.Run.Id == run.Id)
                return current;
            var next = new ReviewData(run);
            next.Load();
            return current = next;
        }
    }

    private ReviewRun Default(IReadOnlyList<ReviewRun> runs) =>
        runs.FirstOrDefault(run => configuredFile != null && SameFile(run.PredictionsFile, configuredFile)) ?? runs[0];

    private ReviewRun? ReadRun(string directory)
    {
        var file = Path.GetFullPath(Path.Combine(directory, ReviewRun.PredictionsName));
        var summaryFile = Path.Combine(directory, ReviewRun.SummaryName);
        var id = Path.GetFileName(directory);
        if (id == StandaloneId || !File.Exists(file) || !File.Exists(summaryFile))
            return null;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(summaryFile)) is not JsonObject summary || summary["overall"] is not JsonObject)
                return null;
            var started = DateTimeOffset.TryParse(JsonStrings.Value(summary["startedUtc"]), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var time) ? time : File.GetLastWriteTimeUtc(summaryFile);
            var dataset = JsonStrings.Value(summary["dataset"]) ?? datasetPath;
            return new(id, Path.GetFullPath(dataset), file, started, summary);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    private static bool SameFile(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
}

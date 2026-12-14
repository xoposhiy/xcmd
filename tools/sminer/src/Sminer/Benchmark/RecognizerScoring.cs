// @implements benchmark-file-action-recognition
using System.Text.Json.Nodes;
using Sminer.Dataset;
using Sminer.Transcripts;

namespace Sminer.Benchmark;

public readonly record struct CallKey(string Agent, string Session, string Call)
{
    internal static CallKey? From(JsonObject row) => Create(
        JsonStrings.Value(row["agent"]), JsonStrings.Value(row["sessionId"]), JsonStrings.Value(row["callId"]));

    internal static CallKey? Create(string? agent, string? session, string? call) =>
        string.IsNullOrEmpty(agent) || string.IsNullOrEmpty(session) || string.IsNullOrEmpty(call)
            ? null : new(agent, session, call);
}

public sealed record FilePrediction(string Path, string? Action);

/// <summary>
/// The comparison is scored on three levels, as in the recognizer benchmark:
/// <c>path</c> compares the paths, <c>family</c> compares Read and Write, and <c>action</c> compares full actions.
/// </summary>
public enum ScoreLevel
{
    Path, Family, Action
}

/// <summary>
/// How one unit compares. <see cref="FullAsPart"/> and <see cref="EmptyRead"/> are not missed or extra:
/// the review shows them as their own groups.
/// </summary>
public enum ScoreResult
{
    Matched,

    /// <summary>In the dataset, not in the prediction.</summary>
    Missed,

    /// <summary>In the prediction, not in the dataset.</summary>
    Extra,

    /// <summary>
    /// The dataset has <c>X.Full</c> and the recognizer has <c>X.Part</c> for the same path and family.
    /// The unit does not count in the scores: the review only shows it as its own group.
    /// </summary>
    FullAsPart,

    /// <summary>The recognizer reads a file that was empty. The dataset cannot show a read of nothing, so the unit does not count.</summary>
    EmptyRead,
}

/// <summary>One scored unit: a path, a path with a family, or a path with an action.</summary>
/// <param name="Value">The family or the action. Null on the path level. For <see cref="ScoreResult.FullAsPart"/> it is the dataset action.</param>
public sealed record Outcome(ScoreLevel Level, string? Value, ScoreResult Result);

/// <summary>
/// The dataset and recognizer categories of one path, for the confusion matrices.
/// A category is <c>None</c> when the side has no such path, <c>Path only</c> when it has the path without an action,
/// or the actions joined with " + ". The coarse categories use families instead of actions.
/// </summary>
/// <param name="Result">Matched when the categories are the same, otherwise the kind of difference. Missed and Extra mark other differences.</param>
public sealed record Confusion(string Reference, string Predicted, string CoarseReference, string CoarsePredicted, ScoreResult Result)
{
    public const string None = "None";
    public const string PathOnly = "Path only";
}

/// <summary>The dataset and recognizer actions for one path of a call. A null action is a path without an action.</summary>
/// <param name="Size">The size of the file snapshot from the dataset, or null when unknown.</param>
public sealed record ComparedPath(string Path, string?[] Dataset, string?[] Recognizer, int[] LabelIndexes, long? Size = null)
{
    public static readonly string[] Families = ["Read", "Write"];

    public IEnumerable<Outcome> Outcomes()
    {
        var path = Score(ScoreLevel.Path, Dataset.Length > 0 ? [""] : [], Recognizer.Length > 0 ? [""] : [])
            .Select(outcome => outcome with { Value = null });
        var family = Families.SelectMany(name =>
        {
            var reference = Actions(Dataset, name).Any() ? new[] { name } : [];
            var predicted = Actions(Recognizer, name).Any() ? new[] { name } : [];
            return IsEmptyRead(name) ? predicted.Select(value => new Outcome(ScoreLevel.Family, value, ScoreResult.EmptyRead))
                : Score(ScoreLevel.Family, reference, predicted);
        });
        var action = Families.SelectMany(name =>
        {
            var reference = Actions(Dataset, name).ToArray();
            var predicted = Actions(Recognizer, name).ToArray();
            if (IsEmptyRead(name))
                return predicted.Select(value => new Outcome(ScoreLevel.Action, value, ScoreResult.EmptyRead));
            if (IsFullAsPart(reference, predicted, name))
                return [new Outcome(ScoreLevel.Action, reference[0], ScoreResult.FullAsPart)];
            return Score(ScoreLevel.Action, reference, predicted);
        });
        return path.Concat(family).Concat(action);
    }

    public Confusion Confusion()
    {
        var reference = Category(Dataset, fine: true);
        var predicted = Category(Recognizer, fine: true);
        var result = Families.Any(IsEmptyRead) ? ScoreResult.EmptyRead
            : reference == predicted ? ScoreResult.Matched
            : Dataset.Length > 0 && Recognizer.Length > 0 && Families.All(family =>
                Actions(Dataset, family).SequenceEqual(Actions(Recognizer, family))
                || IsFullAsPart(Actions(Dataset, family).ToArray(), Actions(Recognizer, family).ToArray(), family)) ? ScoreResult.FullAsPart
            : Dataset.OfType<string>().All(Recognizer.Contains) && Recognizer.Length > 0 ? ScoreResult.Extra : ScoreResult.Missed;
        return new(reference, predicted, Category(Dataset, fine: false), Category(Recognizer, fine: false), result);
    }

    private static string Category(string?[] actions, bool fine)
    {
        if (actions.Length == 0)
            return Benchmark.Confusion.None;
        var named = actions.OfType<string>().Select(action => fine ? action : action.Split('.')[0]).Distinct().Order().ToArray();
        return named.Length == 0 ? Benchmark.Confusion.PathOnly : string.Join(" + ", named);
    }

    /// <summary>The recognizer reads an empty file that the dataset has no read for.</summary>
    private bool IsEmptyRead(string family) =>
        family == "Read" && Size == 0 && !Actions(Dataset, family).Any() && Actions(Recognizer, family).Any();

    private static bool IsFullAsPart(string[] reference, string[] predicted, string family) =>
        reference is [var full] && full == family + ".Full" && predicted is [var part] && part == family + ".Part";

    private static IEnumerable<Outcome> Score(ScoreLevel level, IEnumerable<string> reference, IEnumerable<string> predicted)
    {
        var expected = reference.ToHashSet();
        var found = predicted.ToHashSet();
        return expected.Union(found).Order().Select(value => new Outcome(level, value,
            expected.Contains(value) && found.Contains(value) ? ScoreResult.Matched
            : expected.Contains(value) ? ScoreResult.Missed : ScoreResult.Extra));
    }

    private static IEnumerable<string> Actions(string?[] actions, string family) =>
        actions.OfType<string>().Where(action => action.Split('.')[0] == family).Distinct().Order();

}

public static class RecognizerScoring
{
    public static Dictionary<CallKey, FilePrediction[]> Read(IEnumerable<JsonObject> rows)
    {
        var predictions = new Dictionary<CallKey, FilePrediction[]>();
        foreach (var row in rows)
        {
            if (CallKey.From(row) is not { } key || row["files"] is not JsonArray files)
                continue;
            var parsed = files.OfType<JsonObject>().Select(file => new FilePrediction(
                JsonStrings.Value(file["path"]) ?? "", JsonStrings.Value(file["action"])))
                .Where(file => file.Path.Length > 0).ToArray();
            predictions[key] = parsed;
        }
        return predictions;
    }

    public static ComparedPath[] Compare(JsonObject call, FilePrediction[] files)
    {
        var labels = CallRecords.ReadLabels(call).Select((label, index) => (
            Path: JsonStrings.Value(label["path"]) ?? "",
            Action: JsonStrings.Value(label["action"]),
            Size: Size(label),
            Index: index)).ToLookup(label => PathKey(label.Path));
        var recognized = files.ToLookup(file => PathKey(file.Path));
        return labels.Select(group => group.Key).Concat(recognized.Select(group => group.Key)).Distinct()
            .Select(key => new ComparedPath(
                labels[key].Select(label => label.Path).FirstOrDefault() ?? recognized[key].First().Path,
                labels[key].Select(label => label.Action).Distinct().Order().ToArray(),
                FullAbsorbsPart(recognized[key].Select(file => file.Action)),
                labels[key].Select(label => label.Index).ToArray(),
                labels[key].Select(label => label.Size).FirstOrDefault(size => size != null)))
            .OrderByDescending(row => row.Outcomes().Any(outcome => outcome.Result != ScoreResult.Matched)).ThenBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>A recognizer that gives both <c>X.Full</c> and <c>X.Part</c> for one path means the full action.</summary>
    public static string?[] FullAbsorbsPart(IEnumerable<string?> actions)
    {
        var distinct = actions.Distinct().ToArray();
        return [.. distinct.Where(action => !(action is { } part && part.EndsWith(".Part", StringComparison.Ordinal)
            && distinct.Contains(part[..^".Part".Length] + ".Full"))).Order()];
    }

    /// <summary>The paths of a call without a prediction: only the dataset side.</summary>
    public static ComparedPath[] DatasetOnly(JsonObject call) =>
        [.. CallRecords.ReadLabels(call).Select((label, index) => (Path: JsonStrings.Value(label["path"]) ?? "", Action: JsonStrings.Value(label["action"]), Size: Size(label), Index: index))
            .GroupBy(label => PathKey(label.Path))
            .Select(group => new ComparedPath(group.First().Path,
                group.Select(label => label.Action).Distinct().Order().ToArray(), [], group.Select(label => label.Index).ToArray(),
                group.Select(label => label.Size).FirstOrDefault(size => size != null)))
            .OrderBy(row => row.Path, StringComparer.OrdinalIgnoreCase)];

    public static string Extension(string path)
    {
        var extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return extension.Length == 0 ? "(none)" : extension;
    }

    private static long? Size(JsonObject label) => label["size"] is JsonValue size && size.TryGetValue<long>(out var bytes) ? bytes : null;

    private static string Normalized(string path) => path.Replace('\\', '/');

    private static string PathKey(string path)
    {
        var value = Normalized(path);
        return value.StartsWith("//", StringComparison.Ordinal) || value.Length >= 3 && char.IsAsciiLetter(value[0]) &&
            value[1] == ':' && value[2] == '/' ? value.ToUpperInvariant() : path;
    }
}

// @implements collect-file-action-dataset
using System.Text.Json.Nodes;
using Sminer.Labeling;
using Sminer.Transcripts;

namespace Sminer.Dataset;

/// <summary>The JSON fields of a labeled call that hold labels and candidates.</summary>
public static class CallRecords
{
    public static IEnumerable<JsonObject> ReadLabels(JsonObject call) =>
        (call["labels"] as JsonArray ?? []).OfType<JsonObject>();

    public static JsonArray Labels(IReadOnlyList<FileLabel> labels) => new([.. labels.Select(Label)]);

    /// <summary>
    /// Adds the git state of each labeled file. <paramref name="known"/> gives the states that a record already has;
    /// the other files get their state from <paramref name="classify"/>. A file stays without a state when git fails.
    /// </summary>
    public static JsonArray WithGitStates(JsonArray labels, Func<IEnumerable<string>, IReadOnlyDictionary<string, GitState>> classify,
        IReadOnlyDictionary<string, string>? known = null)
    {
        var objects = labels.OfType<JsonObject>().ToList();
        var path = (JsonObject label) => JsonStrings.Value(label["path"]) ?? "";
        var missing = objects.Select(path).Where(name => known?.ContainsKey(name) != true).ToList();
        var states = missing.Count == 0 ? new Dictionary<string, GitState>() : classify(missing);
        foreach (var label in objects)
        {
            var name = path(label);
            if (known?.GetValueOrDefault(name) is { } state)
                label["git"] = state;
            else if (states.TryGetValue(name, out var found))
                label["git"] = found.Name();
        }
        return labels;
    }

    /// <summary>The git states that the labels of a record have, by path.</summary>
    public static Dictionary<string, string> GitStates(JsonNode? labels) =>
        (labels as JsonArray ?? []).OfType<JsonObject>()
            .Where(label => JsonStrings.Value(label["git"]) != null)
            .GroupBy(label => JsonStrings.Value(label["path"]) ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => JsonStrings.Value(group.First()["git"])!, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The candidates that can change the labels, with the hash of their
    /// snapshot. <paramref name="saveSnapshot"/> stores a content and returns its hash.
    /// </summary>
    public static JsonArray Candidates(IEnumerable<Candidate> candidates, Func<string, string> saveSnapshot) =>
        new([.. candidates.Select(candidate => (JsonNode)new JsonObject
        {
            ["path"] = candidate.Path,
            ["accesses"] = Accesses(candidate.Accesses),
            ["mentioned"] = candidate.Mentioned,
            ["snapshot"] = candidate.Content is { } content ? saveSnapshot(content) : null,
        })]);

    /// <summary>Reads the candidates back. <paramref name="loadSnapshot"/> returns null for an unknown hash.</summary>
    public static IReadOnlyList<Candidate> ReadCandidates(JsonArray candidates, Func<string, string?> loadSnapshot) =>
        [.. candidates.OfType<JsonObject>().Select(candidate => new Candidate(
            JsonStrings.Value(candidate["path"]) ?? "",
            ReadAccesses(candidate["accesses"]),
            candidate["mentioned"]?.GetValue<bool>() ?? false,
            JsonStrings.Value(candidate["snapshot"]) is { } hash ? loadSnapshot(hash) : null))];

    public static AccessKind ReadAccesses(JsonNode? accesses)
    {
        var result = AccessKind.None;
        foreach (var name in (accesses as JsonArray ?? []).Select(JsonStrings.Value))
            foreach (var kind in Enum.GetValues<AccessKind>())
                if (AccessName(kind) == name)
                    result |= kind;
        return result;
    }

    private static JsonNode Label(FileLabel label) => new JsonObject
    {
        ["path"] = label.Path,
        ["action"] = label.Action?.Name(),
        ["accesses"] = Accesses(label.Accesses),
        ["mentioned"] = label.Mentioned,
        ["basis"] = label.Basis.ToString().ToLowerInvariant(),
        ["matched"] = label.Coverage.Matched,
        ["evidence"] = label.Coverage.Evidence,
        ["size"] = label.Size,
        ["samples"] = new JsonArray([.. label.Coverage.Samples.Select(sample => (JsonNode)sample)]),
        ["text"] = label.Action switch
        {
            FileAction.ReadFull or FileAction.ReadPart => "output",
            FileAction.WriteFull or FileAction.WritePart => "input",
            _ => null,
        },
        ["lines"] = Ranges(label.Coverage.TextLines),
    };

    /// <summary>Line indexes as [first, last] ranges, to keep the record short.</summary>
    private static JsonArray Ranges(IReadOnlyList<int> lines)
    {
        var ranges = new JsonArray();
        for (var start = 0; start < lines.Count;)
        {
            var end = start;
            while (end + 1 < lines.Count && lines[end + 1] == lines[end] + 1)
                end++;
            ranges.Add(new JsonArray(lines[start], lines[end]));
            start = end + 1;
        }
        return ranges;
    }

    private static JsonArray Accesses(AccessKind accesses) =>
        new([.. Enum.GetValues<AccessKind>()
            .Where(kind => kind != AccessKind.None && accesses.HasFlag(kind))
            .Select(kind => (JsonNode)AccessName(kind))]);

    /// <summary>"ReadBeforeWrite" becomes "read-before-write".</summary>
    private static string AccessName(AccessKind kind) =>
        string.Concat(kind.ToString().Select((ch, index) =>
            char.IsUpper(ch) ? (index > 0 ? "-" : "") + char.ToLowerInvariant(ch) : ch.ToString()));
}

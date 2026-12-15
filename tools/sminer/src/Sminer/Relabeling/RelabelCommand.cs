// @implements collect-file-action-dataset
using System.Text.Json.Nodes;
using Sminer.Dataset;
using Sminer.Labeling;
using Sminer.Transcripts;

namespace Sminer.Relabeling;

/// <summary>
/// The <c>sminer relabel</c> command: labels the stored calls again with the
/// current labeler, from the stored candidates and snapshots.
/// </summary>
public static class RelabelCommand
{
    public static int Run(string datasetDirectory)
    {
        var store = new DatasetStore(datasetDirectory, AgentHomes.Current());
        if (!Directory.Exists(store.CallsDirectory))
        {
            Console.Error.WriteLine($"No calls in {store.CallsDirectory}.");
            return 1;
        }

        var transcripts = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var tally = new Tally();
        foreach (var file in Directory.EnumerateFiles(store.CallsDirectory, "*.jsonl").Order())
            RelabelFile(file, store, transcripts, tally);
        tally.Print();
        return 0;
    }

    private static void RelabelFile(string file, DatasetStore store, Dictionary<string, string[]> transcripts, Tally tally)
    {
        var lines = new List<string>();
        var changed = false;
        foreach (var line in File.ReadLines(file))
        {
            if (string.IsNullOrWhiteSpace(line) || JsonNode.Parse(line) is not JsonObject record)
            {
                lines.Add(line);
                continue;
            }
            Count(record["labels"], tally.Before);
            var outcome = Relabel(record, store, transcripts);
            tally.Add(outcome);
            Count(record["labels"], tally.After);
            changed |= outcome == Outcome.Relabeled;
            lines.Add(outcome == Outcome.Relabeled ? record.ToJsonString(DatasetStore.Json) : line);
        }
        if (!changed)
            return;
        var temporary = file + ".tmp";
        File.WriteAllLines(temporary, lines);
        File.Move(temporary, file, overwrite: true);
    }

    private enum Outcome
    {
        Relabeled, Kept, NoTranscript
    }

    /// <summary>Counts the outcomes and the label actions before and after the relabeling.</summary>
    private sealed class Tally
    {
        private readonly Dictionary<Outcome, int> outcomes = [];

        public Dictionary<string, int> Before { get; } = [];
        public Dictionary<string, int> After { get; } = [];

        public void Add(Outcome outcome) => outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;

        public void Print()
        {
            Console.WriteLine($"relabeled {outcomes.GetValueOrDefault(Outcome.Relabeled)}, " +
                $"kept {outcomes.GetValueOrDefault(Outcome.Kept)} without stored candidates, " +
                $"{outcomes.GetValueOrDefault(Outcome.NoTranscript)} without transcript records");
            foreach (var action in Before.Keys.Union(After.Keys).Order())
                Console.WriteLine($"  {action,-12} {Before.GetValueOrDefault(action),7} -> {After.GetValueOrDefault(action)}");
        }
    }

    private static Outcome Relabel(JsonObject record, DatasetStore store, Dictionary<string, string[]> transcripts)
    {
        if (record["candidates"] is not JsonArray savedCandidates)
            return Outcome.Kept;

        var transcript = Path.Combine(store.Root, JsonStrings.Value(record["transcript"]) ?? "");
        if (!transcripts.TryGetValue(transcript, out var transcriptLines))
            transcripts[transcript] = transcriptLines = File.Exists(transcript) ? File.ReadAllLines(transcript) : [];
        if (TranscriptCalls.Find(transcriptLines, JsonStrings.Value(record["callId"]) ?? "") is not { } text)
            return Outcome.NoTranscript;

        var candidates = WithTranscriptMentions(
            WithoutHarnessAccesses(CallRecords.ReadCandidates(savedCandidates, store.LoadSnapshot), store.Homes),
            text, JsonStrings.Value(record["cwd"]), store.Homes.UserHome);
        var (newLabels, relevant) = CallLabeler.Run(text, candidates);
        // The git state belongs to the time of the call, so labels keep the stored state of their file.
        record["labels"] = CallRecords.WithGitStates(CallRecords.Labels(newLabels), GitStatus.Classify, CallRecords.GitStates(record["labels"]));
        record["candidates"] = CallRecords.Candidates(relevant, store.SaveSnapshot);
        return Outcome.Relabeled;
    }

    /// <summary>The collector ignores accesses to agent harness files; older runs saved them.</summary>
    private static IReadOnlyList<Candidate> WithoutHarnessAccesses(IReadOnlyList<Candidate> candidates, AgentHomes homes) =>
        [.. candidates.Select(candidate => homes.IsHarnessFile(candidate.Path) ? candidate with { Accesses = AccessKind.None } : candidate)];

    /// <summary>
    /// Finds the mentions of the accessed candidates again in the transcript
    /// text. The saved flag can come from an older suffix rule. A candidate
    /// without accesses is saved only because the text names it.
    /// </summary>
    private static IReadOnlyList<Candidate> WithTranscriptMentions(
        IReadOnlyList<Candidate> candidates, CallText text, string? workingDirectory, string homeDirectory)
    {
        var paths = candidates.Select(candidate => candidate.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var named = PathMentions.Find(text.Input + "\n" + text.Output, workingDirectory, homeDirectory, paths.Contains);
        return [.. candidates.Select(candidate => candidate.Accesses == AccessKind.None
            ? candidate
            : candidate with { Mentioned = named.Contains(candidate.Path) })];
    }

    private static void Count(JsonNode? labels, Dictionary<string, int> counts)
    {
        foreach (var label in (labels as JsonArray ?? []).OfType<JsonObject>())
        {
            var action = JsonStrings.Value(label["action"]) ?? "(path)";
            counts[action] = counts.GetValueOrDefault(action) + 1;
        }
    }
}

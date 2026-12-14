// @implements benchmark-file-action-recognition
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Dataset;
using Sminer.Transcripts;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.ToolCalls;

namespace Sminer.Benchmark;

public static class DifferencesCommand
{
    private const string Usage = """
        sminer differences [--run DIR] [--level path|family|action] [--result missed|extra|full-as-part|empty-read]
                           [--value Read|Write|Read.Full|Read.Part|Write.Full|Write.Part]
                           [--agent NAME] [--tool NAME] [--call ID] [--limit N] [--details]
        Uses the latest run by default. Use --limit 0 for counts by agent and tool.
        """;

    private sealed record Difference(ComparedPath File, Outcome Outcome);
    private sealed record CallDifferences(BenchmarkCall Call, Difference[] Files);

    public static int Run(string runsRoot, string[] args, TextWriter? console = null)
    {
        console ??= Console.Out;
        if (args is ["--help"])
        {
            console.WriteLine(Usage);
            return 0;
        }
        try
        {
            Show(runsRoot, Filters.Parse(args), console);
            return 0;
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"Could not list differences. {error.Message}");
            return 1;
        }
    }

    private static void Show(string runsRoot, Filters filters, TextWriter console)
    {
        var run = FindRun(runsRoot, filters.Run);
        var summary = JsonNode.Parse(File.ReadAllText(Path.Combine(run, BenchmarkRunFiles.Summary)));
        var dataset = JsonStrings.Value(summary?["dataset"]) ?? throw new InvalidDataException("Summary has no dataset path.");
        var inputs = new BenchmarkInputs(Path.GetFullPath(dataset), BenchmarkInputs.SavedFiles(summary), refreshTranscripts: false);
        var (calls, _) = inputs.ReadCalls();
        var predictions = RecognizerScoring.Read(File.ReadLines(Path.Combine(run, BenchmarkRunFiles.Predictions))
            .Select(line => JsonNode.Parse(line)).OfType<JsonObject>());
        var compared = calls.Values.Where(call => filters.Matches(call) && predictions.ContainsKey(call.Key)).ToArray();
        var results = compared.Select(call => Compare(call, predictions[call.Key], filters))
            .Where(item => item.Files.Length > 0)
            .OrderByDescending(item => item.Files.Length)
            .ThenBy(item => item.Call.Key.Agent, StringComparer.Ordinal)
            .ThenBy(item => item.Call.Key.Session, StringComparer.Ordinal)
            .ThenBy(item => item.Call.Key.Call, StringComparer.Ordinal).ToArray();
        var selected = filters.Limit is { } limit ? results.Take(limit).ToArray() : results;
        PrintCounts(run, filters.Level, compared.Length, results, selected.Length, console);
        var details = filters.Details ? ReadDetails(inputs, selected) : null;
        foreach (var item in selected)
            PrintCall(item, details, console);
    }

    private static CallDifferences Compare(BenchmarkCall call, FilePrediction[] predictions, Filters filters)
    {
        var paths = RecognizerScoring.Compare(call.Source, predictions);
        return new(call, paths.SelectMany(path => path.Outcomes().Where(filters.Matches)
            .Select(outcome => new Difference(path, outcome))).ToArray());
    }

    private static string FindRun(string runsRoot, string? requested)
    {
        if (requested != null)
        {
            var path = Directory.Exists(requested) || Path.GetFileName(requested) != requested
                ? requested : Path.Combine(runsRoot, requested);
            return Path.GetFullPath(path);
        }
        if (Directory.Exists(runsRoot) && Directory.EnumerateDirectories(runsRoot)
            .Where(path => File.Exists(Path.Combine(path, "summary.json")) && File.Exists(Path.Combine(path, "predictions.jsonl")))
            .OrderDescending(StringComparer.Ordinal).FirstOrDefault() is { } latest)
            return Path.GetFullPath(latest);
        throw new DirectoryNotFoundException($"No benchmark runs in {runsRoot}. Run benchmark first or pass --run DIR.");
    }

    private static void PrintCounts(string run, ScoreLevel level, int compared, CallDifferences[] results, int shown, TextWriter console)
    {
        console.WriteLine(run);
        console.WriteLine($"{level} differences: {results.Sum(item => item.Files.Length)} in {results.Length} of {compared} compared calls.");
        foreach (var tool in results.GroupBy(item => (item.Call.Key.Agent, item.Call.Tool))
            .OrderByDescending(group => group.Sum(item => item.Files.Length)))
            console.WriteLine($"  {tool.Key.Agent} / {tool.Key.Tool}: {tool.Sum(item => item.Files.Length)} in {tool.Count()} calls");
        if (shown != results.Length)
            console.WriteLine($"Showing {shown} of {results.Length} calls.");
    }

    private static Dictionary<CallKey, ToolCall> ReadDetails(BenchmarkInputs inputs, CallDifferences[] selected)
    {
        var details = new Dictionary<CallKey, ToolCall>();
        foreach (var group in selected.GroupBy(item => item.Call.Transcript))
        {
            if (inputs.Read(group.Key, transcript: true) is not { } data)
                continue;
            var calls = FileActionTranscript.Read(BenchmarkInputs.Lines(data)).Calls.ToLookup(call => call.Id);
            foreach (var item in group)
                if (calls[item.Call.Key.Call].FirstOrDefault() is { } match)
                    details[item.Call.Key] = match.Call;
        }
        return details;
    }

    private static void PrintCall(CallDifferences item, Dictionary<CallKey, ToolCall>? details, TextWriter console)
    {
        var key = item.Call.Key;
        console.WriteLine();
        console.WriteLine($"{key.Agent} / {item.Call.Tool}  {key.Call}  (session {key.Session})");
        foreach (var (file, outcome) in item.Files)
        {
            var categories = file.Confusion();
            console.WriteLine($"  {ResultName(outcome.Result)} {outcome.Value ?? "Path"}  {file.Path}");
            console.WriteLine($"    Dataset [{categories.Reference}]  Recognizer [{categories.Predicted}]");
        }
        if (details == null)
            return;
        if (!details.TryGetValue(key, out var call))
        {
            console.WriteLine("  Call details are unavailable in the saved transcript.");
            return;
        }
        console.WriteLine($"Working directory: {call.WorkingDirectory ?? "(unknown)"}");
        console.WriteLine("Input");
        console.WriteLine(call.Input is ShellInput shell ? shell.Command
            : JsonSerializer.Serialize(call.Input, call.Input.GetType(), DatasetStore.Json));
        console.WriteLine("Output");
        console.WriteLine(call.Result?.Output is { Length: > 0 } output ? output.TrimEnd()
            : call.Result?.HasMedia == true ? "(media result)" : "(no text output)");
    }

    private static string ResultName(ScoreResult result) => result switch
    {
        ScoreResult.FullAsPart => "full-as-part",
        ScoreResult.EmptyRead => "empty-read",
        _ => result.ToString().ToLowerInvariant()
    };

    private sealed record Filters(string? Run, ScoreLevel Level, ScoreResult? Result, string? Value, string? Agent,
        string? Tool, string? Call, int? Limit, bool Details)
    {
        private static readonly string[] ValueOptions = ["--run", "--level", "--result", "--value", "--agent", "--tool", "--call", "--limit"];

        internal bool Matches(BenchmarkCall call) =>
            Matches(Agent, call.Key.Agent) && Matches(Tool, call.Tool) && (Call == null || Call == call.Key.Call);

        internal bool Matches(Outcome outcome) => outcome.Level == Level && Matches(Value, outcome.Value) &&
            (Result.HasValue ? outcome.Result == Result : outcome.Result is ScoreResult.Missed or ScoreResult.Extra or ScoreResult.FullAsPart);

        private static bool Matches(string? filter, string? value) =>
            filter == null || string.Equals(filter, value, StringComparison.OrdinalIgnoreCase);

        internal static Filters Parse(string[] args)
        {
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var index = 0; index < args.Length; index++)
            {
                var name = args[index];
                var value = name == "--details" ? "" : ReadValue(args, name, ref index);
                if (!options.TryAdd(name, value))
                    throw new ArgumentException($"Option {name} was repeated.");
            }
            string? Option(string name) => options.GetValueOrDefault(name);
            var filterValue = Option("--value");
            var level = ParseLevel(Option("--level"), filterValue);
            var result = ParseResult(Option("--result"));
            if (result == ScoreResult.FullAsPart && level != ScoreLevel.Action ||
                result == ScoreResult.EmptyRead && level == ScoreLevel.Path)
                throw new ArgumentException($"{ResultName(result.Value)} is unavailable at the {level} level.");
            return new(Option("--run"), level, result, filterValue, Option("--agent"), Option("--tool"),
                Option("--call"), ParseLimit(Option("--limit")), options.ContainsKey("--details"));
        }

        private static string ReadValue(string[] args, string name, ref int index)
        {
            if (!ValueOptions.Contains(name))
                throw new ArgumentException($"Unknown option {name}.");
            if (++index >= args.Length || string.IsNullOrWhiteSpace(args[index]) || args[index].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Option {name} needs a value.");
            return args[index];
        }

        private static ScoreLevel ParseLevel(string? name, string? value)
        {
            var level = name?.ToLowerInvariant() switch
            {
                "path" => ScoreLevel.Path,
                "family" => ScoreLevel.Family,
                "action" => ScoreLevel.Action,
                null => value == null || value.Contains('.') ? ScoreLevel.Action : ScoreLevel.Family,
                _ => throw new ArgumentException("Choose path, family, or action for --level.")
            };
            if (value == null)
                return level;
            var valid = level switch
            {
                ScoreLevel.Family => ComparedPath.Families.Contains(value, StringComparer.OrdinalIgnoreCase),
                ScoreLevel.Action => ComparedPath.Families.Any(family => Matches(value, family + ".Full") || Matches(value, family + ".Part")),
                _ => false
            };
            if (!valid)
                throw new ArgumentException($"Value {value} is unavailable at the {level} level.");
            return level;
        }

        private static ScoreResult? ParseResult(string? name) => name?.ToLowerInvariant() switch
        {
            null => null,
            "missed" => ScoreResult.Missed,
            "extra" => ScoreResult.Extra,
            "full-as-part" => ScoreResult.FullAsPart,
            "empty-read" => ScoreResult.EmptyRead,
            _ => throw new ArgumentException("Choose missed, extra, full-as-part, or empty-read for --result.")
        };

        private static int? ParseLimit(string? value) => value == null ? null : int.TryParse(value, out var limit) && limit >= 0
            ? limit : throw new ArgumentException("Option --limit needs a nonnegative integer.");
    }
}

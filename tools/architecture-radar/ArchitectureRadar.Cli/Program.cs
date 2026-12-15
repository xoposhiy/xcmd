// @implements code-health, quality-checks
using System.Text.Json;
using ArchitectureRadar.Core;
using ArchitectureRadar.Infrastructure;

namespace ArchitectureRadar.Cli;

internal static class Program
{
    internal const string Usage = "Usage: radar [check | explain <module> | calibrate] [--verbose] [--json [--text]] [--baseline <git-ref>]";

    public static async Task<int> Main(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Usage);
            return 0;
        }
        var options = Options.Parse(args);
        if (options is not null)
            return await Run(options);
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static async Task<int> Run(Options options)
    {
        try
        {
            var root = Repository.FindRoot(Directory.GetCurrentDirectory());
            var configuration = await Repository.ReadConfiguration(root);
            var report = await WorkspaceLoader.Measure(root, configuration, includeClusterEvidence: options.Command == "explain");
            return options.Command switch
            {
                "calibrate" => Calibrate(report, options),
                "explain" => Explain(root, report, options),
                _ => await Show(root, configuration, report, options)
            };
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or
                                      InvalidOperationException or ArgumentException or InvalidDataException)
        {
            var report = new Report([], 0, [], [error.Message]);
            Print(options, report, () => TextReport.Write(report, options.TextOutput, options.Verbose));
            return options.Check || options.Command is "explain" or "calibrate" || options.Baseline is not null ? 1 : 0;
        }
    }

    private static async Task<int> Show(string root, RadarConfiguration configuration, Report report, Options options)
    {
        if (options.Baseline is { } revision && report.Categories.Count > 0)
        {
            var baseline = await GitRevision.Read(root, revision, configuration.Code,
                path => WorkspaceLoader.Measure(path, configuration, baseline: true));
            if (baseline.Categories.Count == 0)
                throw new InvalidDataException(string.Join(Environment.NewLine, baseline.Problems));
            var changes = Comparison.HotSpots(baseline, report);
            Print(options, new
            {
                baseline = revision,
                changes,
                current = report
            },
                () => TextReport.WriteComparison(report, revision, changes, options.TextOutput));
        }
        else
        {
            Print(options, report, () => TextReport.Write(report, options.TextOutput, options.Verbose));
        }
        return options.Check && report.Failed ? 1 : 0;
    }

    private static int Calibrate(Report report, Options options)
    {
        var distributions = Calibration.Distributions(report).ToArray();
        Print(options, new
        {
            distributions,
            report.Problems
        }, () =>
        {
            foreach (var item in distributions)
                options.TextOutput.WriteLine($"{item.Metric}/{item.Kind.ToString().ToLowerInvariant()}: n={item.Count}, median={item.Median}, " +
                    $"p95={item.P95}, p99={item.P99}, max={item.Maximum}, suggested [{item.SuggestedOk}, {item.SuggestedPoor}]");
            TextReport.WriteProblems(report, options.TextOutput);
        });
        return report.Problems.Count == 0 ? 0 : 1;
    }

    private static int Explain(string root, Report report, Options options)
    {
        var module = ModuleName(root, options.Module!);
        var categories = report.Categories.Select(category => new Category(category.Metric, category.Readings.Where(Matches).ToArray()))
            .Where(category => category.Readings.Count > 0).ToArray();

        Print(options, new
        {
            module,
            categories,
            report.Problems
        }, () =>
        {
            if (categories.Length == 0)
                options.TextOutput.WriteLine($"No module matches '{module}'.");
            foreach (var category in categories)
            {
                options.TextOutput.WriteLine(category.Metric.Name);
                foreach (var reading in category.Readings)
                    TextReport.WriteReading(category.Metric, reading, options.TextOutput, ReadingDetail.Explain);
            }
            TextReport.WriteProblems(report, options.TextOutput);
        });
        return categories.Length == 0 || report.Problems.Count > 0 ? 1 : 0;

        bool Matches(Reading reading) =>
            reading.Module.Id == module || reading.Module.Kind != ModuleKind.Function && reading.Module.Name == module ||
            reading.Module.Location?.ToString() == module || reading.Members?.Contains(module, StringComparer.Ordinal) == true ||
            reading.Evidence?.Any(edge => edge.Location.Path == module && reading.Key is not null) == true;
    }

    private static string ModuleName(string root, string argument)
    {
        var module = argument.Replace('\\', '/');
        var colon = module.LastIndexOf(':');
        var hasLine = colon > 1 && int.TryParse(module.AsSpan(colon + 1), out var line) && line > 0;
        var path = hasLine ? module[..colon] : module;
        if (Path.IsPathFullyQualified(path))
            return Repository.Relative(root, path) + (hasLine ? module[colon..] : "");
        return module.StartsWith("./", StringComparison.Ordinal) ? module[2..] : module;
    }

    private static void Print<T>(Options options, T value, Action writeText)
    {
        if (options.Json)
            Console.WriteLine(JsonSerializer.Serialize(value, Repository.Json));
        if (!options.Json || options.Text)
            writeText();
    }
}

internal sealed record Options(string Command, string? Module, bool Verbose, bool Json, bool Text, string? Baseline)
{
    internal bool Check => Command == "check";
    internal TextWriter TextOutput => Json ? Console.Error : Console.Out;

    public static Options? Parse(string[] args)
    {
        var options = new Options("report", null, Verbose: false, Json: false, Text: false, Baseline: null);
        for (var index = 0; index < args.Length && options is not null; index++)
            options = options.Read(args, ref index);
        return options is { Valid: true } ? options : null;
    }

    private bool Valid => !(Baseline is not null && Command is "explain" or "calibrate") && !(Text && !Json);

    private Options? Read(string[] args, ref int index)
    {
        var argument = args[index];
        return argument switch
        {
            "check" or "calibrate" when Command == "report" => this with { Command = argument },
            "explain" when Command == "report" => Value(args, ref index) is { } module ? this with { Command = argument, Module = module } : null,
            "--verbose" when !Verbose => this with { Verbose = true },
            "--json" when !Json => this with { Json = true },
            "--text" when !Text => this with { Text = true },
            "--baseline" when Baseline is null => Value(args, ref index) is { } revision ? this with { Baseline = revision } : null,
            _ => null
        };
    }

    private static string? Value(string[] args, ref int index) =>
        index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal) ? args[++index] : null;
}

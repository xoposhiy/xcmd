// @implements code-health, quality-checks
using ArchitectureRadar.Core;

namespace ArchitectureRadar.Cli;

public enum ReadingDetail
{
    Summary, Verbose, Explain
}

public static class TextReport
{
    public static void Write(Report report, TextWriter output, bool verbose)
    {
        var scope = report.Scope.Length == 0 ? "" : string.Join(", ", report.Scope) + "; ";
        output.WriteLine($"Architecture radar: {report.Critical} critical, {report.Poor} poor ({scope}{report.Files} files)");
        var categories = report.Categories.Select(category => (category, Worst(category)))
            .OrderByDescending(item => item.Item2).ThenBy(item => item.category.Metric.Name, StringComparer.Ordinal);
        foreach (var (category, worst) in categories)
            WriteCategory(category, worst, output, verbose);
        WriteProblems(report, output);
    }

    private static void WriteCategory(Category category, Level worst, TextWriter output, bool verbose)
    {
        var hot = category.Readings.Where(reading => reading.Hot)
            .OrderByDescending(reading => reading.Level).ThenByDescending(reading => reading.Value)
            .ThenBy(reading => reading.Module.Label, StringComparer.Ordinal).ToArray();
        var exceptions = category.Readings.Where(reading => reading.Exception is not null).ToArray();
        if (!verbose && hot.Length == 0 && exceptions.Length == 0)
            return;
        var detail = verbose ? ReadingDetail.Verbose : ReadingDetail.Summary;
        output.WriteLine();
        output.WriteLine($"{LevelName(worst).ToUpperInvariant(),-9} {category.Metric.Name}");
        output.WriteLine($"  {category.Metric.Definition}");
        foreach (var reading in hot.Take(verbose ? hot.Length : 5))
            WriteReading(category.Metric, reading, output, detail);
        if (!verbose && hot.Length > 5)
            output.WriteLine($"  and {hot.Length - 5} more");
        foreach (var reading in exceptions)
            WriteReading(category.Metric, reading, output, detail);
    }

    public static void WriteReading(Metric metric, Reading reading, TextWriter output, ReadingDetail detail = ReadingDetail.Summary)
    {
        var explain = detail == ReadingDetail.Explain;
        var label = ReadingLabel(metric, reading, explain);
        if (metric == Metrics.Rules && reading.Module.Location is { } location)
        {
            output.WriteLine($"  critical  {label}  ({location})");
            return;
        }
        var suffix = reading.Exception is { } exception ? $" (allowed {exception.Allowed}: {exception.Reason})" :
            reading.Detail is null ? "" : $" ({reading.Detail})";
        var level = reading.Exception is null ? LevelName(reading.Level) : "exception";
        output.WriteLine($"  {level,-9} {reading.Value}  {label}{suffix}");
        if (!explain && (metric == Metrics.FileClusters || metric == Metrics.NamespaceClusters))
            return;
        var evidence = reading.Evidence ?? [];
        var shown = detail == ReadingDetail.Summary ? Math.Min(1, evidence.Count) : evidence.Count;
        foreach (var edge in evidence.Take(shown))
            output.WriteLine($"    {edge.From} -> {edge.To}  ({edge.Location})");
        if (shown < evidence.Count)
            output.WriteLine($"    and {evidence.Count - shown} more examples");
    }

    public static void WriteProblems(Report report, TextWriter output)
    {
        if (report.Problems.Count == 0)
            return;
        output.WriteLine();
        output.WriteLine("Configuration or source problems");
        foreach (var problem in report.Problems)
            output.WriteLine($"  {problem}");
    }

    public static void WriteComparison(Report report, string revision, IReadOnlyList<Change> changes, TextWriter output)
    {
        output.WriteLine($"Architecture radar compared with {revision}: {changes.Count(item => item.Kind == "new")} new, " +
            $"{changes.Count(item => item.Kind == "removed")} removed, {changes.Count(item => item.Kind == "changed")} changed");
        foreach (var change in changes)
        {
            var reading = (change.After ?? change.Before)!;
            var metric = Metrics.All.Single(item => item.Id == change.Metric);
            var before = change.Before is null ? "" : $" from {change.Before.Value} {LevelName(change.Before.Level)}";
            output.WriteLine($"  {change.Kind,-7} {metric.Name}: {ReadingLabel(metric, reading)} ({reading.Value} {LevelName(reading.Level)}{before})");
        }
        WriteProblems(report, output);
    }

    private static string ReadingLabel(Metric metric, Reading reading, bool explain = false)
    {
        if (metric != Metrics.FileClusters || reading.Members is not { Count: > 0 } members)
            return reading.Module.Label;

        var shown = explain ? members.Count : Math.Min(3, members.Count);
        var remaining = members.Count - shown;
        var files = string.Join(" + ", members.Take(shown));
        var more = remaining > 0 ? $" + {remaining} more" : "";
        return $"{files}{more} ({members.Count} files total)";
    }

    private static Level Worst(Category category) =>
        category.Readings.Where(reading => reading.Hot).Select(reading => reading.Level).DefaultIfEmpty(Level.Ok).Max();

    private static string LevelName(Level level) => level.ToString().ToLowerInvariant();
}

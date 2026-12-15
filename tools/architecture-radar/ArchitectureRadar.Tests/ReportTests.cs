// @tests code-health, quality-checks
using ArchitectureRadar.Cli;
using ArchitectureRadar.Core;
using Xunit;

namespace ArchitectureRadar.Tests;

public sealed class ReportTests
{
    [Fact]
    public void TextReportLimitsRowsAndKeepsExceptionsVisible()
    {
        var readings = Enumerable.Range(1, 7).Select(value => Reading(value.ToString(), value, Level.Poor)).ToArray();
        var exception = Reading("Large", 20, Level.Critical) with
        {
            Exception = new("Large", "sloc", 20, "Sample reason")
        };
        var report = new Report(["app"], 9,
            [new(Metrics.Sloc, [.. readings, exception]), new(Metrics.Rules, [Reading("Forbidden", 1, Level.Critical)]),
             new(Metrics.Parameters, [Reading("Small", 0, Level.Ok)])], []);

        using var output = new StringWriter();
        TextReport.Write(report, output, verbose: false);
        var text = output.ToString();
        Assert.Contains("1 critical, 7 poor", text, StringComparison.Ordinal);
        Assert.Contains("and 2 more", text, StringComparison.Ordinal);
        Assert.Contains("Large (allowed 20: Sample reason)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Small", text, StringComparison.Ordinal);
        Assert.Contains("POOR      SLOC", text, StringComparison.Ordinal);
        Assert.True(text.IndexOf("Dependency rules", StringComparison.Ordinal) < text.IndexOf("SLOC", StringComparison.Ordinal));
    }

    [Fact]
    public void ExplainShowsAllFilesAndTheirDependencyExamples()
    {
        using var output = new StringWriter();
        TextReport.WriteReading(Metrics.FileClusters, FileCluster(), output, ReadingDetail.Explain);
        var text = output.ToString();

        Assert.Contains("Largest.cs + Second.cs + Third.cs + Fourth.cs + Smallest.cs (5 files total)", text, StringComparison.Ordinal);
        Assert.Contains("Largest.cs -> Second.cs  (Largest.cs:7)", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextReportShowsThreeLargestFilesAndCountsWithoutDependencyExamples(bool verbose)
    {
        var report = new Report(["app"], 5, [new(Metrics.FileClusters, [FileCluster()])], []);

        using var output = new StringWriter();
        TextReport.Write(report, output, verbose);
        var text = output.ToString();

        Assert.Contains("Largest.cs + Second.cs + Third.cs + 2 more (5 files total)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Smallest.cs", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Largest.cs -> Second.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ComparisonIgnoresLineMovementAndReportsNewRemovedAndChangedValues()
    {
        var baseline = ReportWith(Reading("gone", 3, Level.Poor), Reading("same", 4, Level.Poor), Reading("raised", 5, Level.Poor));
        var moved = Reading("same", 4, Level.Poor);
        var current = ReportWith(moved with
        {
            Module = moved.Module with
            {
                Location = new Location("same", 50)
            }
        },
            Reading("raised", 8, Level.Critical), Reading("new", 1, Level.Poor));

        Assert.Equal(new[] { "removed", "new", "changed" }, Comparison.HotSpots(baseline, current).Select(item => item.Kind));

        static Report ReportWith(params Reading[] items) => new([], 0, [new(Metrics.Cognitive, items)], []);
    }

    private static Reading Reading(string name, int value, Level level) => new(new(ModuleKind.File, name, name), value, level);

    private static Reading FileCluster() =>
        Reading("File cluster", 520, Level.Poor) with
        {
            Members = ["Largest.cs", "Second.cs", "Third.cs", "Fourth.cs", "Smallest.cs"],
            Evidence = [new("Largest.cs", "Second.cs", new Location("Largest.cs", 7))]
        };
}

// @tests code-health, quality-checks
using ArchitectureRadar.Core;
using ArchitectureRadar.Core.Sources;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ArchitectureRadar.Tests;

internal static class SampleSources
{
    internal static SourceModel Model(params (string Path, string Code, bool Measure)[] files)
    {
        var trees = files.Select(file => CSharpSyntaxTree.ParseText(file.Code, path: file.Path)).ToArray();
        var reference = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        var compilation = CSharpCompilation.Create("Example", trees, [reference], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var analysis = new SourceAnalysis(compilation, "@implements");
        return new SourceModel(["Example"], trees.Select((tree, index) =>
            analysis.Read(files[index].Path, tree, files[index].Measure, files[index].Measure)).ToArray(),
            new HashSet<string>(StringComparer.Ordinal) { "System" });
    }

    internal static RadarConfiguration Policy(params Rule[] rules)
    {
        var levels = Metrics.All.Where(metric => metric.Kinds.Length > 0).ToDictionary(metric => metric.Id,
            metric => metric.Kinds.ToDictionary(kind => kind, _ => new[] { 0, 0 }), StringComparer.Ordinal);
        return new RadarConfiguration(new CodeScope(["**/*.csproj"]), "@implements", new DuplicateSettings(12), levels, rules, []);
    }

    internal static IReadOnlyList<Reading> Readings(Report report, Metric metric) =>
        report.Categories.Single(category => category.Metric == metric).Readings;
}

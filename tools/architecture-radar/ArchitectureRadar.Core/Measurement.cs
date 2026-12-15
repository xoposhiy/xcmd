// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

public static class Measurement
{
    public static Report Run(SourceModel model, RadarConfiguration configuration, string[] scope,
        bool includeClusterEvidence = true)
    {
        var problems = configuration.Validate().ToList();
        if (problems.Count != 0)
            return new Report(scope, 0, [], problems);
        var sources = model.Files.Where(file => file.Measured).ToArray();
        var files = sources.GroupBy(file => file.Path, StringComparer.Ordinal).Select(Merge)
            .OrderBy(file => file.Path, StringComparer.Ordinal).ToArray();

        var readings = new Readings(configuration, includeClusterEvidence);
        readings.MeasureAssemblies(sources, model.Assemblies.Except(files.Select(file => file.Assembly), StringComparer.Ordinal));
        readings.MeasureNamespaces(files);
        readings.MeasureFiles(files);
        readings.MeasureStories(files);
        readings.MeasureClusters(files);
        DependencyRules.Check(model, configuration.Rules, problems, readings[Metrics.Rules]);
        ApplyExceptions(configuration, readings, problems);

        return new Report(scope, files.Length, readings.Categories(),
            problems.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    }

    private static void ApplyExceptions(RadarConfiguration configuration, Readings readings, List<string> problems)
    {
        foreach (var exception in configuration.Exceptions)
        {
            var metric = Metrics.All.Single(item => item.Id == exception.Metric);
            var matches = readings[metric].Select((reading, index) => (reading, index)).Where(item =>
                (exception.Kind is null || item.reading.Module.Kind == exception.Kind) && Matches(exception, item.reading.Module)).ToArray();
            var label = $"{exception.Metric} on '{exception.Module}'";
            if (matches.Length != 1)
            {
                problems.Add($"Exception for {label} matches {matches.Length} modules. Expected one.");
                continue;
            }

            var (reading, index) = matches[0];
            var (_, poor) = configuration.Limits(metric, reading.Module.Kind);
            if (reading.Exception is not null)
                problems.Add($"Duplicate exception for {label}.");
            else if (reading.Level != Level.Critical)
                problems.Add($"Stale exception for {label}. Value {reading.Value} fits the limit {poor}.");
            else if (exception.Allowed <= poor)
                problems.Add($"Exception for {label} must allow more than {poor}.");
            else if (reading.Value > exception.Allowed)
                problems.Add($"Exception for {label} allows {exception.Allowed}. Value is {reading.Value}.");
            else
                readings[metric][index] = reading with
                {
                    Exception = exception
                };
        }
    }

    private static bool Matches(MetricException exception, Module module) =>
        exception.Module == module.Id || (module.Kind != ModuleKind.Function && exception.Module == module.Name) ||
        exception.Module == module.Location?.ToString() || exception.Module == module.Label;

    private static SourceFile Merge(IGrouping<string, SourceFile> parts)
    {
        var file = parts.First();
        return parts.Skip(1).Any() ? file with
        {
            NeedsStory = parts.Any(part => part.NeedsStory),
            DeclaredTypes = parts.SelectMany(part => part.DeclaredTypes).Distinct().ToArray(),
            Uses = parts.SelectMany(part => part.Uses).Distinct().ToArray()
        } : file;
    }
}

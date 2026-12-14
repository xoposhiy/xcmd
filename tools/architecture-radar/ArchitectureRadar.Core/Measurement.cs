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
        var values = Metrics.All.ToDictionary(metric => metric, _ => new List<Reading>());
        var namespaces = files.SelectMany(file => file.NamespaceSloc.Keys).Distinct(StringComparer.Ordinal).ToArray();

        foreach (var group in sources.GroupBy(file => file.Assembly, StringComparer.Ordinal))
        {
            var module = Named(ModuleKind.Assembly, group.Key);
            Add(Metrics.ModuleComplexity, module, group.Sum(Complexity));
        }
        foreach (var assembly in model.Assemblies.Except(files.Select(file => file.Assembly), StringComparer.Ordinal))
        {
            Add(Metrics.ModuleComplexity, Named(ModuleKind.Assembly, assembly), 0);
        }

        foreach (var group in files.SelectMany(file => file.NamespaceSloc.Select(sloc => (file, sloc)))
            .GroupBy(item => item.sloc.Key, StringComparer.Ordinal))
        {
            var module = Named(ModuleKind.Namespace, group.Key);
            Add(Metrics.Sloc, module, group.Sum(item => item.sloc.Value));
            Add(Metrics.ModuleComplexity, module, group.Sum(item =>
                item.file.Functions.Where(function => function.Namespace == group.Key).Sum(function => function.Complexity)));
        }

        var tangling = new Dictionary<string, int>(StringComparer.Ordinal);
        var duplicates = DuplicateBlocks.Find(files, configuration.Duplicates.MinimumTokens);
        for (var index = 0; index < files.Length; index++)
        {
            MeasureFile(files[index], duplicates[index], tangling);
        }
        foreach (var name in namespaces)
            Add(Metrics.Tangling, Named(ModuleKind.Namespace, name), tangling.GetValueOrDefault(name));

        foreach (var story in files.SelectMany(file => file.Stories.Select(story => (story, file)))
            .GroupBy(item => item.story, StringComparer.Ordinal))
        {
            var complexities = story.Select(item => Complexity(item.file)).ToArray();
            Add(Metrics.Scattering, Named(ModuleKind.Story, story.Key), complexities.Sum() - complexities.Max(),
                $"{complexities.Length} files");
        }

        var fileSloc = files.ToDictionary(file => file.Path, file => file.Sloc, StringComparer.Ordinal);
        AddClusters(Metrics.FileClusters, ModuleKind.File, DependencyGraph.Files(files), fileSloc.Keys,
            file => fileSloc[file]);
        AddClusters(Metrics.NamespaceClusters, ModuleKind.Namespace, DependencyGraph.Namespaces(files, sourceTargetsOnly: true), namespaces,
            _ => 1);
        DependencyRules.Check(model, configuration.Rules, problems, values[Metrics.Rules]);
        ApplyExceptions(configuration, values, problems);

        return new Report(scope, files.Length, Metrics.All.Select(metric => new Category(metric,
            values[metric].Distinct().OrderBy(reading => reading.Module.Id, StringComparer.Ordinal)
                .ThenBy(reading => reading.Module.Location?.Path, StringComparer.Ordinal)
                .ThenBy(reading => reading.Module.Location?.Line).ToArray())).ToArray(),
            problems.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());

        void MeasureFile(SourceFile file, IReadOnlyList<Duplicate> blocks, Dictionary<string, int> totals)
        {
            var module = Named(ModuleKind.File, file.Path);
            var complexity = Complexity(file);
            Add(Metrics.Sloc, module, file.Sloc);
            Add(Metrics.ModuleComplexity, module, complexity);
            var additional = Math.Max(0, file.Stories.Count - 1);
            var fileTangling = complexity * additional;
            Add(Metrics.Tangling, module, fileTangling, $"{file.Stories.Count} stories, complexity {complexity}");
            foreach (var name in file.NamespaceSloc.Keys)
                totals[name] = totals.GetValueOrDefault(name) + fileTangling;
            Add(Metrics.Duplicates, module, blocks.Count, blocks.Count == 0 ? null : $"{configuration.Duplicates.MinimumTokens}+ tokens per block",
                evidence: blocks.Select(block => new Dependency($"{block.Length} tokens", block.Other.ToString(),
                    new Location(file.Path, file.Tokens[block.Start].Line))).ToArray());
            if (file.NeedsStory)
                values[Metrics.MissingStory].Add(new Reading(module, file.Stories.Count == 0 ? 1 : 0,
                    file.Stories.Count == 0 ? Level.Poor : Level.Ok));

            foreach (var function in file.Functions)
            {
                var functionModule = new Module(ModuleKind.Function, $"{file.Path}|{function.Id}", function.Name, function.Location);
                Add(Metrics.Sloc, functionModule, function.Sloc);
                Add(Metrics.Parameters, functionModule, function.Parameters);
                Add(Metrics.Cognitive, functionModule, function.Complexity);
            }
        }

        void AddClusters(Metric metric, ModuleKind kind, IEnumerable<Dependency> edges, IEnumerable<string> names,
            Func<string, int> memberSize)
        {
            var clusters = DependencyGraph.Clusters(edges, names).ToArray();
            foreach (var cluster in clusters)
            {
                var members = cluster.Members.OrderByDescending(memberSize).ThenBy(name => name, StringComparer.Ordinal).ToArray();
                var detail = kind == ModuleKind.Namespace ? $"{members.Length} members" : null;
                Add(metric, Named(kind, string.Join(" + ", cluster.Members)), members.Sum(memberSize),
                    detail, members, includeClusterEvidence ? cluster.Evidence : null);
            }
            foreach (var name in names.Except(clusters.SelectMany(cluster => cluster.Members), StringComparer.Ordinal))
                Add(metric, Named(kind, name), 0);
        }

        void Add(Metric metric, Module module, int value, string? detail = null, string[]? members = null,
            Dependency[]? evidence = null)
        {
            var (ok, poor) = configuration.Limits(metric, module.Kind);
            var level = value > poor ? Level.Critical : value > ok ? Level.Poor : Level.Ok;
            values[metric].Add(new Reading(module, value, level, detail, members, evidence));
        }
    }

    private static void ApplyExceptions(RadarConfiguration configuration, Dictionary<Metric, List<Reading>> values, List<string> problems)
    {
        foreach (var exception in configuration.Exceptions)
        {
            var metric = Metrics.All.Single(item => item.Id == exception.Metric);
            var matches = values[metric].Select((reading, index) => (reading, index)).Where(item =>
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
                values[metric][index] = reading with
                {
                    Exception = exception
                };
        }
    }

    private static bool Matches(MetricException exception, Module module) =>
        exception.Module == module.Id || (module.Kind != ModuleKind.Function && exception.Module == module.Name) ||
        exception.Module == module.Location?.ToString() || exception.Module == module.Label;

    private static int Complexity(SourceFile file) => file.Functions.Sum(function => function.Complexity);
    private static Module Named(ModuleKind kind, string name) => new(kind, name, name);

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

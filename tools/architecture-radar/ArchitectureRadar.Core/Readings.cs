// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

/// <summary>Collects the readings of each metric and rates every value against the configured limits.</summary>
internal sealed class Readings(RadarConfiguration configuration, bool includeClusterEvidence)
{
    private readonly Dictionary<Metric, List<Reading>> values = Metrics.All.ToDictionary(metric => metric, _ => new List<Reading>());

    public List<Reading> this[Metric metric] => values[metric];

    public Category[] Categories() => Metrics.All.Select(metric => new Category(metric,
        values[metric].Distinct().OrderBy(reading => reading.Module.Id, StringComparer.Ordinal)
            .ThenBy(reading => reading.Module.Location?.Path, StringComparer.Ordinal)
            .ThenBy(reading => reading.Module.Location?.Line).ToArray())).ToArray();

    public void MeasureAssemblies(IEnumerable<SourceFile> sources, IEnumerable<string> assembliesWithoutFiles)
    {
        foreach (var group in sources.GroupBy(file => file.Assembly, StringComparer.Ordinal))
            Add(Metrics.ModuleComplexity, Named(ModuleKind.Assembly, group.Key), group.Sum(Complexity));
        foreach (var assembly in assembliesWithoutFiles)
            Add(Metrics.ModuleComplexity, Named(ModuleKind.Assembly, assembly), 0);
    }

    public void MeasureNamespaces(SourceFile[] files)
    {
        foreach (var group in files.SelectMany(file => file.NamespaceSloc.Select(sloc => (file, sloc)))
            .GroupBy(item => item.sloc.Key, StringComparer.Ordinal))
        {
            var module = Named(ModuleKind.Namespace, group.Key);
            Add(Metrics.Sloc, module, group.Sum(item => item.sloc.Value));
            Add(Metrics.ModuleComplexity, module, group.Sum(item =>
                item.file.Functions.Where(function => function.Namespace == group.Key).Sum(function => function.Complexity)));
        }
    }

    public void MeasureFiles(SourceFile[] files)
    {
        var tangling = new Dictionary<string, int>(StringComparer.Ordinal);
        var duplicates = DuplicateBlocks.Find(files, configuration.Duplicates.MinimumTokens);
        for (var index = 0; index < files.Length; index++)
        {
            var fileTangling = MeasureFile(files[index], duplicates[index]);
            foreach (var name in files[index].NamespaceSloc.Keys)
                tangling[name] = tangling.GetValueOrDefault(name) + fileTangling;
        }
        foreach (var name in Namespaces(files))
            Add(Metrics.Tangling, Named(ModuleKind.Namespace, name), tangling.GetValueOrDefault(name));
    }

    public void MeasureStories(SourceFile[] files)
    {
        foreach (var story in files.SelectMany(file => file.Stories.Select(story => (story, file)))
            .GroupBy(item => item.story, StringComparer.Ordinal))
        {
            var complexities = story.Select(item => Complexity(item.file)).ToArray();
            Add(Metrics.Scattering, Named(ModuleKind.Story, story.Key), complexities.Sum() - complexities.Max(),
                $"{complexities.Length} files");
        }
    }

    public void MeasureClusters(SourceFile[] files)
    {
        var fileSloc = files.ToDictionary(file => file.Path, file => file.Sloc, StringComparer.Ordinal);
        AddClusters(Metrics.FileClusters, DependencyGraph.Files(files), fileSloc.Keys, file => fileSloc[file]);
        AddClusters(Metrics.NamespaceClusters, DependencyGraph.Namespaces(files, sourceTargetsOnly: true), Namespaces(files), _ => 1);
    }

    /// <returns>The story tangling of the file.</returns>
    private int MeasureFile(SourceFile file, IReadOnlyList<Duplicate> blocks)
    {
        var module = Named(ModuleKind.File, file.Path);
        var complexity = Complexity(file);
        Add(Metrics.Sloc, module, file.Sloc);
        Add(Metrics.ModuleComplexity, module, complexity);
        var tangling = complexity * Math.Max(0, file.Stories.Count - 1);
        Add(Metrics.Tangling, module, tangling, $"{file.Stories.Count} stories, complexity {complexity}");
        var minimumTokens = configuration.Duplicates.MinimumTokens;
        values[Metrics.Duplicates].Add(Rate(Metrics.Duplicates, module, blocks.Count) with
        {
            Detail = blocks.Count == 0 ? null : $"{minimumTokens}+ tokens per block",
            Evidence = blocks.Select(block => new Dependency($"{block.Length} tokens", block.Other.ToString(),
                new Location(file.Path, file.Tokens[block.Start].Line))).ToArray()
        });
        if (file.NeedsStory)
            values[Metrics.MissingStory].Add(new Reading(module, file.Stories.Count == 0 ? 1 : 0,
                file.Stories.Count == 0 ? Level.Poor : Level.Ok));
        MeasureFunctions(file);
        return tangling;
    }

    private void MeasureFunctions(SourceFile file)
    {
        foreach (var function in file.Functions)
        {
            var module = new Module(ModuleKind.Function, $"{file.Path}|{function.Id}", function.Name, function.Location);
            Add(Metrics.Sloc, module, function.Sloc);
            Add(Metrics.Parameters, module, function.Parameters);
            Add(Metrics.Cognitive, module, function.Complexity);
        }
    }

    private void AddClusters(Metric metric, IEnumerable<Dependency> edges, IEnumerable<string> names, Func<string, int> memberSize)
    {
        var kind = metric.Kinds.Single();
        var clusters = DependencyGraph.Clusters(edges, names).ToArray();
        foreach (var cluster in clusters)
        {
            var members = cluster.Members.OrderByDescending(memberSize).ThenBy(name => name, StringComparer.Ordinal).ToArray();
            values[metric].Add(Rate(metric, Named(kind, string.Join(" + ", cluster.Members)), members.Sum(memberSize)) with
            {
                Detail = kind == ModuleKind.Namespace ? $"{members.Length} members" : null,
                Members = members,
                Evidence = includeClusterEvidence ? cluster.Evidence : null
            });
        }
        foreach (var name in names.Except(clusters.SelectMany(cluster => cluster.Members), StringComparer.Ordinal))
            Add(metric, Named(kind, name), 0);
    }

    private void Add(Metric metric, Module module, int value, string? detail = null) =>
        values[metric].Add(Rate(metric, module, value) with
        {
            Detail = detail
        });

    private Reading Rate(Metric metric, Module module, int value)
    {
        var (ok, poor) = configuration.Limits(metric, module.Kind);
        var level = value > poor ? Level.Critical : value > ok ? Level.Poor : Level.Ok;
        return new Reading(module, value, level);
    }

    private static string[] Namespaces(SourceFile[] files) =>
        files.SelectMany(file => file.NamespaceSloc.Keys).Distinct(StringComparer.Ordinal).ToArray();

    private static int Complexity(SourceFile file) => file.Functions.Sum(function => function.Complexity);
    private static Module Named(ModuleKind kind, string name) => new(kind, name, name);
}

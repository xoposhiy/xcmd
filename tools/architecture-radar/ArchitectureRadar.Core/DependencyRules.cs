// @implements quality-checks
namespace ArchitectureRadar.Core;

internal static class DependencyRules
{
    public static void Check(SourceModel model, Rule[] rules, List<string> problems, List<Reading> readings)
    {
        var sources = model.Files.SelectMany(file => file.NamespaceSloc.Keys
            .Concat(file.DeclaredTypes.Select(type => type.Namespace))
            .Concat(file.Uses.Select(use => use.FromNamespace))).ToHashSet(StringComparer.Ordinal);
        var known = model.KnownNamespaces.Concat(sources).ToHashSet(StringComparer.Ordinal);
        var bySource = DependencyGraph.Namespaces(model.Files).Distinct().ToLookup(edge => edge.From, StringComparer.Ordinal);

        foreach (var rule in rules)
        {
            CheckPatterns(rule, sources, known, problems);
            foreach (var source in sources)
                Record(Violations(rule, source, bySource[source]), readings);
        }
    }

    private static void CheckPatterns(Rule rule, HashSet<string> sources, HashSet<string> known, List<string> problems)
    {
        var from = Source(rule);
        if (!sources.Any(name => NamespacePattern.Matches(from, ModuleName(name, rule.AllowOnly?.ModuleDepth))))
            problems.Add($"Rule source pattern '{from}' matches no source namespace.");
        foreach (var pattern in NamespacePattern.All(rule).Skip(1).Distinct(StringComparer.Ordinal))
        {
            if (!known.Any(name => NamespacePattern.Matches(pattern, name)))
                problems.Add($"Rule pattern '{pattern}' matches no code.");
        }
    }

    private static IEnumerable<Dependency> Violations(Rule rule, string source, IEnumerable<Dependency> edges)
    {
        var from = Source(rule);
        var forbidden = Enumerable.Empty<Dependency>();
        if (rule.Forbid is { } forbid && NamespacePattern.Matches(from, source))
            forbidden = edges.Where(edge => MatchesAny(forbid.To, edge.To));
        if (rule.AllowOnly is { } allow && NamespacePattern.Matches(from, ModuleName(source, allow.ModuleDepth)))
            forbidden = forbidden.Concat(edges.Where(edge => Forbidden(allow, source, edge.To)));
        return forbidden;
    }

    private static string Source(Rule rule) => rule.Forbid?.From ?? rule.AllowOnly!.From;

    private static bool Forbidden(AllowOnlyRule rule, string from, string to)
    {
        if (rule.Within is not null && !MatchesAny(rule.Within, to))
            return false;
        var sourceModule = ModuleName(from, rule.ModuleDepth);
        if (sourceModule == ModuleName(to, rule.ModuleDepth) || MatchesAny(rule.Shared ?? [], to))
            return false;
        return rule.Allow is null || !rule.Allow.Any(entry => NamespacePattern.Matches(entry.Key, sourceModule) && MatchesAny(entry.Value, to));
    }

    private static string ModuleName(string name, int? depth) =>
        depth is null ? name : string.Join(".", name.Split('.').Take(depth.Value));

    private static bool MatchesAny(string[] patterns, string name) =>
        patterns.Any(pattern => NamespacePattern.Matches(pattern, name));

    private static void Record(IEnumerable<Dependency> edges, List<Reading> readings)
    {
        foreach (var edge in edges)
        {
            var label = $"{edge.From} -> {edge.To}";
            var module = new Module(ModuleKind.Namespace, edge.From, label, edge.Location);
            readings.Add(new Reading(module, 1, Level.Critical, Evidence: [edge], Key: $"{label}|{edge.Location.Path}"));
        }
    }
}

// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

internal sealed record Cluster(string[] Members, Dependency[] Evidence);

internal static class DependencyGraph
{
    public static IEnumerable<Dependency> Namespaces(IReadOnlyList<SourceFile> files, bool sourceTargetsOnly = false)
    {
        var declarations = sourceTargetsOnly ? files.SelectMany(file => file.DeclaredTypes).ToHashSet() : null;
        foreach (var use in files.SelectMany(file => file.Uses))
        {
            if (use.FromNamespace != use.Target.Namespace && (declarations is null || declarations.Contains(use.Target)))
                yield return new Dependency(use.FromNamespace, use.Target.Namespace, use.Location);
        }
    }

    public static IEnumerable<Dependency> Files(SourceFile[] files)
    {
        var declarations = files.SelectMany(file => file.DeclaredTypes.Select(type => (type, file.Path)))
            .ToLookup(item => item.type, item => item.Path);
        foreach (var file in files)
            foreach (var use in file.Uses)
                foreach (var target in declarations[use.Target])
                {
                    if (file.Path != target)
                        yield return new Dependency(file.Path, target, use.Location);
                }
    }

    public static IEnumerable<Cluster> Clusters(IEnumerable<Dependency> dependencies, IEnumerable<string> modules)
    {
        var names = modules.ToHashSet(StringComparer.Ordinal);
        var edges = dependencies.Where(edge => names.Contains(edge.To) && names.Contains(edge.From))
            .OrderBy(edge => edge.Location.Path, StringComparer.Ordinal).ThenBy(edge => edge.Location.Line)
            .DistinctBy(edge => (edge.From, edge.To)).ToLookup(edge => edge.From, StringComparer.Ordinal);
        return new ClusterSearch(edges).FindAll(names.Order(StringComparer.Ordinal));
    }

    /// <summary>Finds strongly connected components with Tarjan's algorithm.</summary>
    private sealed class ClusterSearch(ILookup<string, Dependency> edges)
    {
        private readonly Dictionary<string, int> numbers = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> low = new(StringComparer.Ordinal);
        private readonly Stack<string> stack = new();
        private readonly HashSet<string> active = new(StringComparer.Ordinal);
        private readonly List<Cluster> clusters = [];

        public List<Cluster> FindAll(IEnumerable<string> names)
        {
            foreach (var name in names)
            {
                if (!numbers.ContainsKey(name))
                    Visit(name);
            }
            return clusters;
        }

        private void Visit(string name)
        {
            low[name] = numbers[name] = numbers.Count;
            stack.Push(name);
            active.Add(name);
            foreach (var edge in edges[name])
            {
                if (!numbers.TryGetValue(edge.To, out var number))
                {
                    Visit(edge.To);
                    low[name] = Math.Min(low[name], low[edge.To]);
                }
                else if (active.Contains(edge.To))
                {
                    low[name] = Math.Min(low[name], number);
                }
            }

            if (low[name] == numbers[name])
                AddCluster(PopComponent(name));
        }

        private HashSet<string> PopComponent(string root)
        {
            var members = new HashSet<string>(StringComparer.Ordinal);
            string member;
            do
            {
                member = stack.Pop();
                active.Remove(member);
                members.Add(member);
            } while (member != root);
            return members;
        }

        private void AddCluster(HashSet<string> members)
        {
            if (members.Count <= 1)
                return;
            var sortedMembers = members.Order(StringComparer.Ordinal).ToArray();
            var evidence = sortedMembers.SelectMany(source => edges[source].Where(edge => members.Contains(edge.To))).ToArray();
            clusters.Add(new Cluster(sortedMembers, evidence));
        }
    }
}

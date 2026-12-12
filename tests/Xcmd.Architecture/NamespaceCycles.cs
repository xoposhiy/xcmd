// @implements quality-checks
using ArchUnitNET.Domain;

namespace Xcmd.Architecture;

internal static class NamespaceCycles
{
    public static void Check(ArchUnitNET.Domain.Architecture architecture)
    {
        var cycles = Find(architecture, static type => type.Assembly?.Name is "Xcmd.Core" or "Xcmd.Infrastructure" or "Xcmd.Desktop").ToArray();
        foreach (var cycle in cycles)
            Console.WriteLine($"ERROR Namespace cycle: {cycle.Path} ({cycle.Reference})");

        if (cycles.Length > 0) throw new InvalidOperationException("Production namespaces have cyclic dependencies.");
        Console.WriteLine("PASS namespace cycles");
    }

    internal static IEnumerable<((string From, string To) Edge, string Path, string Reference)> Find(
        ArchUnitNET.Domain.Architecture architecture, Func<IType, bool> included)
    {
        var edges = architecture.Types.Where(included).SelectMany(type => type.Dependencies)
            .Where(dependency => included(dependency.Target) && dependency.Origin.Namespace.FullName != dependency.Target.Namespace.FullName)
            .ToLookup(dependency => (From: dependency.Origin.Namespace.FullName, To: dependency.Target.Namespace.FullName));
        var targets = edges.Select(edge => edge.Key).ToLookup(edge => edge.From, edge => edge.To);
        foreach (var edge in edges.OrderBy(edge => edge.Key.From, StringComparer.Ordinal).ThenBy(edge => edge.Key.To, StringComparer.Ordinal))
        {
            var path = ReturnPath(targets, edge.Key.To, edge.Key.From);
            if (path.Count == 0) continue;

            var reference = edge.OrderBy(item => item.Origin.FullName, StringComparer.Ordinal)
                .ThenBy(item => item.Target.FullName, StringComparer.Ordinal).First();
            yield return (edge.Key, string.Join(" -> ", path.Prepend(edge.Key.From)), $"{reference.Origin.FullName} -> {reference.Target.FullName}");
        }
    }

    private static List<string> ReturnPath(ILookup<string, string> targets, string start, string end)
    {
        var previous = new Dictionary<string, string?>(StringComparer.Ordinal) { [start] = null };
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var current))
        {
            if (current == end)
            {
                var path = new List<string>();
                for (string? node = current; node != null; node = previous[node]) path.Add(node);
                path.Reverse();
                return path;
            }

            foreach (var target in targets[current].Order(StringComparer.Ordinal))
                if (previous.TryAdd(target, current)) queue.Enqueue(target);
        }

        return [];
    }
}

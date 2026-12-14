// @implements code-health
namespace ArchitectureRadar.Core;

public sealed record Change(string Metric, Reading? Before, Reading? After)
{
    public string Kind => Before is null ? "new" : After is null ? "removed" : "changed";
}

public static class Comparison
{
    public static IReadOnlyList<Change> HotSpots(Report baseline, Report current)
    {
        var changes = new List<Change>();
        foreach (var category in current.Categories)
        {
            var before = Hot(baseline.Categories.SingleOrDefault(item => item.Metric.Id == category.Metric.Id));
            var after = Hot(category);
            foreach (var key in before.Select(group => group.Key).Union(after.Select(group => group.Key))
                .OrderBy(key => key.Kind).ThenBy(key => key.Id, StringComparer.Ordinal))
            {
                var oldReadings = before[key].OrderBy(reading => reading.Value).ToArray();
                var newReadings = after[key].OrderBy(reading => reading.Value).ToArray();
                for (var index = 0; index < Math.Max(oldReadings.Length, newReadings.Length); index++)
                {
                    var previous = oldReadings.ElementAtOrDefault(index);
                    var next = newReadings.ElementAtOrDefault(index);
                    if (previous is null || next is null || previous.Value != next.Value || previous.Level != next.Level)
                        changes.Add(new Change(category.Metric.Id, previous, next));
                }
            }
        }
        return changes;

        static ILookup<(ModuleKind Kind, string Id), Reading> Hot(Category? category) =>
            (category?.Readings ?? []).Where(reading => reading.Hot)
                .ToLookup(reading => (reading.Module.Kind, reading.Key ?? reading.Module.Id));
    }
}

public sealed record Distribution(string Metric, ModuleKind Kind, int Count, int Median, int P95, int P99, int Maximum)
{
    public int SuggestedOk => Metric == Metrics.NamespaceClusters.Id ? Math.Min(1, P95) : P95;
    public int SuggestedPoor => P99;
}

public static class Calibration
{
    public static IEnumerable<Distribution> Distributions(Report report) =>
        report.Categories.Where(category => category.Metric.Kinds.Length > 0)
            .SelectMany(category => category.Readings.GroupBy(reading => reading.Module.Kind).OrderBy(group => group.Key)
                .Select(group => Describe(category.Metric, group.Key, group.Select(reading => reading.Value).Order().ToArray())));

    private static Distribution Describe(Metric metric, ModuleKind kind, int[] values) =>
        new(metric.Id, kind, values.Length, values.Percentile(.5), values.Percentile(.95), values.Percentile(.99), values[^1]);

    private static int Percentile(this int[] values, double fraction) => values[(int)Math.Ceiling(values.Length * fraction) - 1];
}

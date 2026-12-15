// @implements recent-locations, restore-workspace
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Lifecycle;

public sealed record DirectoryUsage(string Path, long Visits, double Weight, DateTimeOffset LastVisited);
public sealed record DirectorySuggestion(string Path, long Visits, double Score);

public sealed class DirectoryUsageBook
{
    private const int Capacity = 512;
    private readonly Dictionary<string, DirectoryUsage> locations = new(StringComparer.OrdinalIgnoreCase);
    private readonly RecentDirectories recent = new();

    public void RecordWork(string path)
    {
        if (path.Length > 0)
            recent.Visit(path);
    }

    public string[] HistoryFor(string current, bool includeCurrent)
    {
        var previous = recent.Paths.Where(path => !path.Equals(current, StringComparison.OrdinalIgnoreCase));
        return (includeCurrent ? previous.Prepend(current) : previous).ToArray();
    }

    public string[] CaptureHistory() => recent.Paths.ToArray();

    public void RestoreWorkspace(WorkspaceState state, string leftDirectory, string rightDirectory)
    {
        recent.Restore(state.GetDirectoryHistory());
        RememberRestoredDirectory(state.Left, leftDirectory);
        RememberRestoredDirectory(state.Right, rightDirectory);
        Restore(state.UsageVersion >= 2 ? state.Usage ?? [] : []);
        Seed((state.Left.History ?? []).Concat(state.Right.History ?? []).Append(state.Left.DirectoryPath).Append(state.Right.DirectoryPath));
    }

    private void RememberRestoredDirectory(PanelState saved, string current)
    {
        if (current.Length > 0 && !current.Equals(saved.DirectoryPath, StringComparison.OrdinalIgnoreCase))
            recent.Visit(current);
    }

    public DirectoryUsage[] Capture() => locations.Values.ToArray();

    public void Restore(IEnumerable<DirectoryUsage> saved)
    {
        locations.Clear();
        foreach (var location in saved.Where(location => Qualifies(location.Path)).Take(Capacity))
            locations[location.Path] = location;
    }

    public void Seed(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!Qualifies(path))
                continue;
            if (locations.Count == Capacity)
                break;
            locations.TryAdd(path, new(path, 0, 0, DateTimeOffset.MinValue));
        }
    }

    public void Visit(string path, DateTimeOffset now)
    {
        if (!Qualifies(path))
            return;
        var previous = locations.GetValueOrDefault(path);
        var weight = previous == null ? 0 : Score(previous, now);
        var visits = previous == null ? 1 : Math.Min(previous.Visits, long.MaxValue - 1) + 1;
        locations[path] = new(path, visits, weight + 1, now);
        if (locations.Count <= Capacity)
            return;
        var lowest = locations.Values.OrderBy(location => Score(location, now)).ThenBy(location => location.LastVisited).First();
        locations.Remove(lowest.Path);
    }

    public DirectorySuggestion[] Suggest(string current, DateTimeOffset now, int count = 30) => locations.Values
        .Where(location => !location.Path.Equals(current, StringComparison.OrdinalIgnoreCase))
        .Select(location => new DirectorySuggestion(location.Path, location.Visits, Score(location, now)))
        .OrderByDescending(location => location.Score)
        .ThenBy(location => location.Path, StringComparer.OrdinalIgnoreCase)
        .Take(count).ToArray();

    private static double Score(DirectoryUsage location, DateTimeOffset now) =>
        location.Weight * Math.Pow(0.5, Math.Max(0, (now - location.LastVisited).TotalDays) / 3);

    private static bool Qualifies(string path) => !ArchivePath.IsEntry(path) && !IsRoot(path);

    private static bool IsRoot(string path) => Path.TrimEndingDirectorySeparator(path).Equals(
        Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path) ?? ""), StringComparison.OrdinalIgnoreCase);
}

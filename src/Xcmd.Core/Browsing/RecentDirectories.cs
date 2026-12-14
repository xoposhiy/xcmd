// @implements recent-locations
namespace Xcmd.Core.Browsing;

internal sealed class RecentDirectories
{
    public const int Capacity = 100;
    private readonly List<string> paths = [];

    public IReadOnlyList<string> Paths => paths;
    public void Clear() => paths.Clear();

    public void Visit(string path)
    {
        paths.RemoveAll(previous => previous.Equals(path, StringComparison.OrdinalIgnoreCase));
        paths.Insert(0, path);
        if (paths.Count > Capacity)
            paths.RemoveAt(Capacity);
    }

    public void Restore(IEnumerable<string> newestFirst)
    {
        paths.Clear();
        paths.AddRange(newestFirst.Distinct(StringComparer.OrdinalIgnoreCase).Take(Capacity));
    }
}

// @implements see-repository-state
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Features.Panels.Git;

internal sealed class GitStatusProjection
{
    private readonly string? root;
    private readonly HashSet<string> ignored = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> trackedIgnored = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> untrackedTrees = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GitRowStatus> changes = new(StringComparer.OrdinalIgnoreCase);

    public GitStatusProjection(GitStatus? status)
    {
        if (status?.Root == null)
            return;
        root = Normalize(status.Root);
        ignored.Add(Absolute(".git"));
        IndexIgnoredPaths(status);
        IndexTrackedIgnoredPaths(status);
        IndexChanges(status);
    }

    private void IndexIgnoredPaths(GitStatus status)
    {
        foreach (var path in status.IgnoredPaths)
            ignored.Add(Absolute(path));
    }

    private void IndexTrackedIgnoredPaths(GitStatus status)
    {
        foreach (var relative in status.TrackedIgnoredPaths)
            foreach (var path in AncestorsWithinRoot(Absolute(relative)))
                trackedIgnored.Add(path);
    }

    private void IndexChanges(GitStatus status)
    {
        foreach (var entry in status.Paths)
        {
            if (entry.Unstaged.HasFlag(GitChange.Untracked) && entry.Path.EndsWith('/'))
                untrackedTrees.Add(Absolute(entry.Path));
            Add(entry.Path, entry.Staged, entry.Unstaged);
            if (entry.OriginalPath != null && (entry.Staged | entry.Unstaged).HasFlag(GitChange.Renamed))
                Add(entry.OriginalPath, entry.Staged, entry.Unstaged);
        }
    }

    public bool Contains(string path)
    {
        var fullPath = Normalize(path);
        if (!IsWithinRoot(fullPath))
            return false;
        foreach (var current in AncestorsWithinRoot(fullPath))
        {
            if (ignored.Contains(current))
                return changes.ContainsKey(fullPath) || trackedIgnored.Contains(fullPath);
        }
        return true;
    }

    public GitRowStatus For(string path)
    {
        var fullPath = Normalize(path);
        var status = (changes.GetValueOrDefault(fullPath) ?? GitRowStatus.Empty) with
        {
            TrackedIgnored = trackedIgnored.Contains(fullPath)
        };
        if (IsIgnored(fullPath))
            return status with
            {
                Ignored = true
            };
        foreach (var current in AncestorsWithinRoot(fullPath))
        {
            if (untrackedTrees.Contains(current))
                return status with
                {
                    Unstaged = status.Unstaged | GitChange.Untracked
                };
        }
        return status;
    }

    private bool IsIgnored(string path)
    {
        return AncestorsWithinRoot(path).Any(ignored.Contains);
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private string Absolute(string path) => Normalize(Path.Combine(root!, path.Replace('/', Path.DirectorySeparatorChar)));

    private IEnumerable<string> AncestorsWithinRoot(string path)
    {
        for (var current = path; IsWithinRoot(current);)
        {
            yield return current;
            if (current.Equals(root, StringComparison.OrdinalIgnoreCase))
                yield break;
            var parent = Path.GetDirectoryName(current);
            if (parent == null || parent.Equals(current, StringComparison.OrdinalIgnoreCase))
                yield break;
            current = parent;
        }
    }

    private bool IsWithinRoot(string? path) => root != null && path != null &&
        (path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
         path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    private void Add(string relativePath, GitChange staged, GitChange unstaged)
    {
        foreach (var path in AncestorsWithinRoot(Absolute(relativePath)))
        {
            var prior = changes.GetValueOrDefault(path) ?? GitRowStatus.Empty;
            changes[path] = new(prior.Staged | staged, prior.Unstaged | unstaged);
        }
    }
}

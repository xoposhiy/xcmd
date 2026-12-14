// @implements collect-file-action-dataset
using Sminer.Labeling;

namespace Sminer.Collection;

/// <summary>
/// Finds files that a call saved through a temporary file. Such a save writes
/// a new file next to the target and renames it over the target, so ETW shows
/// no write of the target itself.
/// </summary>
public static class AtomicSaves
{
    /// <summary>
    /// Adds <see cref="AccessKind.Modified"/> to the mentioned files that changed
    /// after <paramref name="started"/> in a directory where the call renamed a
    /// written file. The rename keeps out the changes that other programs make
    /// at the same time.
    /// </summary>
    public static void Mark(Dictionary<string, AccessKind> accesses, IEnumerable<string> mentions, DateTime started)
    {
        var directories = accesses
            .Where(access => access.Value.HasFlag(AccessKind.Write) && access.Value.HasFlag(AccessKind.Rename))
            .Select(access => Path.GetDirectoryName(access.Key))
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (directories.Count == 0)
            return;

        foreach (var path in mentions)
        {
            if (accesses.GetValueOrDefault(path).HasFlag(AccessKind.Write))
                continue;
            if (Path.GetDirectoryName(path) is not { } directory || !directories.Contains(directory))
                continue;
            try
            {
                if (File.GetLastWriteTime(path) >= started)
                    accesses[path] = accesses.GetValueOrDefault(path) | AccessKind.Modified;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }
}

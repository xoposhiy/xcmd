// @implements clipboard-transfer
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public static class ClipboardTransferPlanner
{
    // A source that is already in the destination folder gets a copy with a free copy name, and a cut leaves it in place.
    // Other sources go to the destination in one copy or move request.
    public static async Task<IReadOnlyList<FileOperationRequest>> PlanAsync(IFileOperationStore store,
        FileEntry[] sources, string destination, bool cut, CancellationToken cancellationToken)
    {
        if (await store.InspectAsync(destination, cancellationToken) is not { IsDirectory: true })
            throw new IOException("The destination folder is no longer available.");
        var requests = new List<FileOperationRequest>();
        var transfers = new List<FileEntry>();
        var names = new CopyNames(store, destination, cancellationToken);
        foreach (var source in TopLevelSources(sources))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!source.FullPath.Equals(Path.Combine(destination, source.Name), StringComparison.OrdinalIgnoreCase))
                transfers.Add(source);
            else if (!cut)
                requests.Add(new(FileOperationKind.Copy, [source], destination, await names.ReserveAsync(source)));
        }
        if (transfers.Count > 0)
            requests.Add(new(cut ? FileOperationKind.Move : FileOperationKind.Copy, transfers.ToArray(), destination));
        foreach (var request in requests)
            FileOperationRules.ValidateRequest(request);
        return requests;
    }

    // Distinct sources without the sources inside a selected folder.
    private static FileEntry[] TopLevelSources(FileEntry[] sources)
    {
        var distinct = sources.DistinctBy(source => source.FullPath, StringComparer.OrdinalIgnoreCase).ToArray();
        return distinct.Where(source => !distinct.Any(parent => parent != source && parent.IsDirectory &&
            source.FullPath.StartsWith(Path.TrimEndingDirectorySeparator(parent.FullPath) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    // Finds copy names that neither exist in the destination nor belong to an earlier copy of the same plan.
    private sealed class CopyNames(IFileOperationStore store, string destination, CancellationToken cancellationToken)
    {
        private readonly HashSet<string> reserved = new(StringComparer.OrdinalIgnoreCase);

        public async Task<string> ReserveAsync(FileEntry source)
        {
            var number = 0;
            string name;
            string target;
            do
            {
                name = FileOperationNames.CopyName(source, ++number);
                target = Path.Combine(destination, name);
            }
            while (reserved.Contains(target) || await store.InspectAsync(target, cancellationToken) != null);
            reserved.Add(target);
            return name;
        }
    }
}

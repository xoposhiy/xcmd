// @implements read-working-file-diff
namespace Xcmd.Core.Reader;

public enum ViewerGitStatus
{
    OutsideRepository, NotTracked, Ignored, Unchanged, Changed, Staged, PartiallyStaged, Conflicted, Unavailable, Snapshot
}

public enum ViewerDiffKind
{
    Context, StagedAddition, StagedDeletion, UnstagedAddition, UnstagedDeletion, Addition, Deletion
}

public sealed record ViewerDiffRow(string Text, ViewerDiffKind Kind, int WorkingLine, bool OnDisk = false, int SourceLine = 0);
public sealed record ViewerDiffRange(int BeforeStart, int BeforeCount, int AfterStart, int AfterCount);
// The lines of one file in the last commit, in the index and on disk.
public sealed record ViewerFileVersions(string[] Head, string[] Index, string[] Working);

public static class ViewerDiff
{
    public static string[] Lines(string text)
    {
        if (text.Length == 0)
            return [];
        var lines = text.Split('\n');
        return text.EndsWith('\n') ? lines[..^1] : lines;
    }

    public static IReadOnlyList<ViewerDiffRow> Merge(ViewerFileVersions versions,
        IReadOnlyList<ViewerDiffRange> staged, IReadOnlyList<ViewerDiffRange> unstaged, bool twoWay)
    {
        var (head, index, working) = versions;
        var stagedRemovals = staged.Where(range => range.BeforeCount > 0).ToDictionary(range => range.AfterStart);
        var workingAdditions = unstaged.Where(range => range.AfterCount > 0).ToDictionary(range => range.BeforeStart + range.BeforeCount);
        var stagedAdditions = MarkLines(index.Length, staged.Select(range => (range.AfterStart, range.AfterCount)));
        var workingRemovals = MarkLines(index.Length, unstaged.Select(range => (range.BeforeStart, range.BeforeCount)));
        var rows = new DiffRows(working, twoWay);

        // The index is the shared coordinate system for both comparisons.
        for (var position = 0; position <= index.Length; position++)
        {
            if (stagedRemovals.TryGetValue(position, out var removed))
                rows.AddStagedDeletions(head, removed);
            if (workingAdditions.TryGetValue(position, out var added))
                rows.AddWorkingLines(added);
            if (position < index.Length)
                rows.AddIndexLine(index[position], position, stagedAdditions[position], workingRemovals[position]);
        }
        return rows.Items;
    }

    private sealed class DiffRows(string[] working, bool twoWay)
    {
        private readonly List<ViewerDiffRow> items = new(working.Length);
        private int workingLine;
        public IReadOnlyList<ViewerDiffRow> Items => items;

        public void AddStagedDeletions(string[] head, ViewerDiffRange removed)
        {
            for (var line = removed.BeforeStart; line < removed.BeforeStart + removed.BeforeCount; line++)
                items.Add(new(head[line], ViewerDiffKind.StagedDeletion, workingLine, SourceLine: line));
        }

        public void AddWorkingLines(ViewerDiffRange added)
        {
            var addition = twoWay ? ViewerDiffKind.Addition : ViewerDiffKind.UnstagedAddition;
            for (var line = added.AfterStart; line < added.AfterStart + added.AfterCount; line++)
                items.Add(new(working[line], addition, workingLine++, OnDisk: true));
        }

        public void AddIndexLine(string text, int position, bool staged, bool removed)
        {
            var kind = staged ? ViewerDiffKind.StagedAddition : ViewerDiffKind.Context;
            if (!removed)
            {
                items.Add(new(working[workingLine], kind, workingLine, OnDisk: true));
                workingLine++;
                return;
            }

            // A line added to the index and then removed on disk belongs to both changes.
            if (staged)
                items.Add(new(text, kind, workingLine, SourceLine: position));
            var deletion = twoWay ? ViewerDiffKind.Deletion : ViewerDiffKind.UnstagedDeletion;
            items.Add(new(text, deletion, workingLine, SourceLine: position));
        }
    }

    private static bool[] MarkLines(int length, IEnumerable<(int Start, int Count)> ranges)
    {
        var result = new bool[length];
        foreach (var (start, count) in ranges)
            Array.Fill(result, true, start, count);
        return result;
    }
}

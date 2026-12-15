// @implements read-working-file-diff
using System.Buffers;

namespace Xcmd.Core.Reader;

public readonly record struct ViewerDiffEdit(int Start, int Length);

public static class ViewerDiffEdits
{
    private const int ComparisonCells = 8_000_000;

    public static IReadOnlyDictionary<int, ViewerDiffEdit[]> Find(IReadOnlyList<ViewerDiffRow> rows, CancellationToken token = default)
    {
        var finder = new EditFinder(rows, new ComparisonBudget(ComparisonCells), token);
        foreach (var block in ChangeBlocks(rows, token))
        {
            finder.Pair(block, ViewerDiffKind.StagedDeletion, ViewerDiffKind.StagedAddition);
            finder.Pair(block, ViewerDiffKind.UnstagedDeletion, ViewerDiffKind.UnstagedAddition);
            finder.Pair(block, ViewerDiffKind.Deletion, ViewerDiffKind.Addition);
        }
        return finder.Edits;
    }

    // Adjacent changed rows between context rows. End is exclusive.
    private readonly record struct ChangeBlock(int Start, int End);

    private static IEnumerable<ChangeBlock> ChangeBlocks(IReadOnlyList<ViewerDiffRow> rows, CancellationToken token)
    {
        for (var start = 0; start < rows.Count;)
        {
            token.ThrowIfCancellationRequested();
            if (rows[start].Kind == ViewerDiffKind.Context)
            {
                start++;
                continue;
            }
            var end = start + 1;
            while (end < rows.Count && rows[end].Kind != ViewerDiffKind.Context)
                end++;
            yield return new(start, end);
            start = end;
        }
    }

    // Limits the total size of the character tables for one diff, so that large diffs stay fast.
    private sealed class ComparisonBudget(int cells)
    {
        public bool TrySpend(int requested)
        {
            if (requested > cells)
                return false;
            cells -= requested;
            return true;
        }
    }

    private sealed class EditFinder(IReadOnlyList<ViewerDiffRow> rows, ComparisonBudget budget, CancellationToken token)
    {
        public Dictionary<int, ViewerDiffEdit[]> Edits { get; } = [];

        // Pairs each deletion with a similar addition that follows the previous pair, in row order.
        public void Pair(ChangeBlock block, ViewerDiffKind deletion, ViewerDiffKind addition)
        {
            var additions = new List<int>();
            for (var row = block.Start; row < block.End; row++)
                if (rows[row].Kind == addition)
                    additions.Add(row);
            var next = 0;
            for (var row = block.Start; row < block.End && next < additions.Count; row++)
            {
                if (rows[row].Kind != deletion)
                    continue;
                token.ThrowIfCancellationRequested();
                var (best, chosen) = FindBestMatch(rows[row].Text, additions, next);
                if (best == null)
                    continue;
                Edits[row] = best.Before;
                Edits[additions[chosen]] = best.After;
                next = chosen + 1;
            }
        }

        private (Match? Match, int Index) FindBestMatch(string deleted, List<int> additions, int next)
        {
            Match? best = null;
            var chosen = next;
            for (var candidate = next; candidate < Math.Min(next + 4, additions.Count); candidate++)
            {
                var match = Compare(deleted, rows[additions[candidate]].Text, budget);
                if (match == null || match.Score <= (best?.Score ?? 0))
                    continue;
                best = match;
                chosen = candidate;
                if (match.Score == 1)
                    break;
            }
            return (best, chosen);
        }
    }

    private sealed record Match(double Score, ViewerDiffEdit[] Before, ViewerDiffEdit[] After);

    private static Match? Compare(string before, string after, ComparisonBudget budget)
    {
        var length = Math.Max(before.Length, after.Length);
        if (length == 0 || Math.Min(before.Length, after.Length) < length * 0.6)
            return null;
        var prefix = before.AsSpan().CommonPrefixLength(after);
        if (prefix == length)
            return new(1, [], []);
        if (prefix > 0 && char.IsHighSurrogate(before[prefix - 1]))
            prefix--;
        var suffix = Suffix(before.AsSpan(prefix), after.AsSpan(prefix));
        var left = before.AsSpan(prefix, before.Length - prefix - suffix);
        var right = after.AsSpan(prefix, after.Length - prefix - suffix);
        var pairs = CommonPairs(left, right, budget);
        var shared = prefix + suffix + pairs.Count;
        if (shared < 2 || shared < length * 0.6 || !HasContent(before, prefix, suffix, pairs))
            return null;
        return new((double)shared / length, Edits(before, prefix, suffix, pairs.Select(pair => pair.Left)),
            Edits(after, prefix, suffix, pairs.Select(pair => pair.Right)));
    }

    private static int Suffix(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var length = 0;
        while (length < Math.Min(left.Length, right.Length) && left[^(length + 1)] == right[^(length + 1)])
            length++;
        return length > 0 && char.IsLowSurrogate(left[^length]) ? length - 1 : length;
    }

    private static bool HasContent(string text, int prefix, int suffix, List<(int Left, int Right)> pairs) =>
        !text.AsSpan(0, prefix).IsWhiteSpace() || !text.AsSpan(text.Length - suffix).IsWhiteSpace() ||
        pairs.Any(pair => !char.IsWhiteSpace(text[prefix + pair.Left]));

    private static List<(int Left, int Right)> CommonPairs(ReadOnlySpan<char> left, ReadOnlySpan<char> right, ComparisonBudget budget)
    {
        if (left.IsEmpty || right.IsEmpty || left.Length > 256 || right.Length > 256)
            return [];
        var cells = TableCells(left, right);
        if (!budget.TrySpend(cells))
            return [];
        var table = ArrayPool<int>.Shared.Rent(cells);
        try
        {
            FillTable(left, right, table);
            return ReadPairs(left, right, table);
        }
        finally { ArrayPool<int>.Shared.Return(table); }
    }

    // The table has one row per character of left and one column per character of right, plus a zero row and column.
    private static int TableCells(ReadOnlySpan<char> left, ReadOnlySpan<char> right) => (left.Length + 1) * (right.Length + 1);

    private static void FillTable(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int[] table)
    {
        var width = right.Length + 1;
        var cells = TableCells(left, right);
        Array.Clear(table, left.Length * width, width);
        for (var i = cells - width - 1; i >= 0; i--)
        {
            var column = i % width;
            table[i] = column == right.Length ? 0 : Same(left[i / width], right[column])
                ? table[i + width + 1] + 1
                : Math.Max(table[i + 1], table[i + width]);
        }
    }

    private static List<(int Left, int Right)> ReadPairs(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int[] table)
    {
        var width = right.Length + 1;
        var pairs = new List<(int Left, int Right)>();
        for (int i = 0, j = 0; i < left.Length && j < right.Length;)
        {
            if (Same(left[i], right[j]))
                pairs.Add((i++, j++));
            else if (table[(i + 1) * width + j] >= table[i * width + j + 1])
                i++;
            else
                j++;
        }
        return pairs;
    }

    private static bool Same(char left, char right) => left == right && !char.IsSurrogate(left);

    private static ViewerDiffEdit[] Edits(string text, int prefix, int suffix, IEnumerable<int> matches)
    {
        var edits = new List<ViewerDiffEdit>();
        var start = prefix;
        foreach (var end in matches.Select(position => prefix + position).Append(text.Length - suffix))
        {
            if (end > start)
                edits.Add(new(start, end - start));
            start = end + 1;
        }
        return edits.ToArray();
    }
}

// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

internal sealed record Duplicate(int Start, int Length, Location Other);

internal static class DuplicateBlocks
{
    private const ulong Factor = 16777619;
    private readonly record struct Window(int File, int Start);

    public static IReadOnlyList<Duplicate>[] Find(SourceFile[] files, int minimum)
    {
        var index = new Dictionary<ulong, List<Window>>();
        var matches = files.Select(_ => new List<Duplicate>()).ToArray();
        ulong leadingFactor = 1;
        for (var i = 1; i < minimum; i++)
            leadingFactor = unchecked(leadingFactor * Factor);

        for (var file = 0; file < files.Length; file++)
        {
            var hashes = files[file].Tokens.Select(token => unchecked((uint)StringComparer.Ordinal.GetHashCode(token.Value))).ToArray();
            if (hashes.Length < minimum)
                continue;
            var hash = hashes.Take(minimum).Aggregate(0UL, (sum, token) => unchecked(sum * Factor + token));
            for (var start = 0; start + minimum <= hashes.Length; start++)
            {
                if (start > 0)
                    hash = unchecked((hash - hashes[start - 1] * leadingFactor) * Factor + hashes[start + minimum - 1]);
                if (!index.TryGetValue(hash, out var previous))
                    index.Add(hash, previous = []);
                var window = new Window(file, start);
                RecordMatches(files, matches, window, previous, minimum);
                previous.Add(window);
            }
        }

        return matches.Select(Maximal).ToArray();
    }

    private static void RecordMatches(SourceFile[] files, List<Duplicate>[] matches, Window current, List<Window> previous, int minimum)
    {
        var file = files[current.File];
        foreach (var other in previous)
        {
            var otherFile = files[other.File];
            var maximum = current.File == other.File ? current.Start - other.Start : int.MaxValue;
            if (maximum < minimum)
                continue;
            if (current.Start > 0 && other.Start > 0 && file.Tokens[current.Start - 1].Value == otherFile.Tokens[other.Start - 1].Value)
                continue;
            var count = SharedLength(file.Tokens, current.Start, otherFile.Tokens, other.Start, maximum);
            if (count < minimum)
                continue;
            matches[current.File].Add(new Duplicate(current.Start, count, new Location(otherFile.Path, otherFile.Tokens[other.Start].Line)));
            matches[other.File].Add(new Duplicate(other.Start, count, new Location(file.Path, file.Tokens[current.Start].Line)));
        }
    }

    private static int SharedLength(IReadOnlyList<CodeToken> left, int first, IReadOnlyList<CodeToken> right, int second, int maximum)
    {
        var count = 0;
        var limit = Math.Min(maximum, Math.Min(left.Count - first, right.Count - second));
        while (count < limit && left[first + count].Value == right[second + count].Value)
            count++;
        return count;
    }

    private static IReadOnlyList<Duplicate> Maximal(List<Duplicate> matches)
    {
        var end = 0;
        var blocks = new List<Duplicate>();
        foreach (var block in matches.OrderBy(match => match.Start).ThenByDescending(match => match.Length)
            .ThenBy(match => match.Other.Path, StringComparer.Ordinal).ThenBy(match => match.Other.Line))
        {
            if (block.Start + block.Length <= end)
                continue;
            blocks.Add(block);
            end = block.Start + block.Length;
        }
        return blocks;
    }
}

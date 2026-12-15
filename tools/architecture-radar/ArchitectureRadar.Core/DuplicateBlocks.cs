// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

internal sealed record Duplicate(int Start, int Length, Location Other);

internal sealed class DuplicateBlocks
{
    private const ulong Factor = 16777619;
    private readonly record struct Window(int File, int Start);

    private readonly SourceFile[] files;
    private readonly int minimum;
    private readonly List<Duplicate>[] matches;

    private DuplicateBlocks(SourceFile[] files, int minimum)
    {
        this.files = files;
        this.minimum = minimum;
        matches = files.Select(_ => new List<Duplicate>()).ToArray();
    }

    public static IReadOnlyList<Duplicate>[] Find(SourceFile[] files, int minimum)
    {
        var search = new DuplicateBlocks(files, minimum);
        search.FindAll();
        return search.matches.Select(Maximal).ToArray();
    }

    private void FindAll()
    {
        var index = new Dictionary<ulong, List<Window>>();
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
                RecordMatches(window, previous);
                previous.Add(window);
            }
        }
    }

    private void RecordMatches(Window current, List<Window> previous)
    {
        foreach (var other in previous)
        {
            var maximum = current.File == other.File ? current.Start - other.Start : int.MaxValue;
            if (maximum < minimum || ContinuesEarlierMatch(current, other))
                continue;
            var count = SharedLength(current, other, maximum);
            if (count < minimum)
                continue;
            matches[current.File].Add(new Duplicate(current.Start, count, StartOf(other)));
            matches[other.File].Add(new Duplicate(other.Start, count, StartOf(current)));
        }
    }

    private bool ContinuesEarlierMatch(Window current, Window other) =>
        current.Start > 0 && other.Start > 0 && Token(current, -1) == Token(other, -1);

    private int SharedLength(Window current, Window other, int maximum)
    {
        var count = 0;
        var limit = Math.Min(maximum, Math.Min(files[current.File].Tokens.Count - current.Start, files[other.File].Tokens.Count - other.Start));
        while (count < limit && Token(current, count) == Token(other, count))
            count++;
        return count;
    }

    private string Token(Window window, int offset) => files[window.File].Tokens[window.Start + offset].Value;

    private Location StartOf(Window window) => new(files[window.File].Path, files[window.File].Tokens[window.Start].Line);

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

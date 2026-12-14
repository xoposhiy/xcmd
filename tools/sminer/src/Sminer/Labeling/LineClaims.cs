// @implements collect-file-action-dataset
namespace Sminer.Labeling;

/// <summary>The call text lines that one file gives, with the file lines they match.</summary>
public sealed record LineClaim(FileLines File, IReadOnlyList<(int TextPosition, int FilePosition)> Pairs)
{
    public bool IsEmpty => Pairs.Count == 0;

    public int LongestRun
    {
        get
        {
            int longest = 0, run = 0;
            for (var index = 0; index < Pairs.Count; index++)
            {
                var continues = index > 0
                    && Pairs[index].TextPosition == Pairs[index - 1].TextPosition + 1
                    && Pairs[index].FilePosition == Pairs[index - 1].FilePosition + 1;
                run = continues ? run + 1 : 1;
                longest = Math.Max(longest, run);
            }
            return longest;
        }
    }

    /// <summary>The share of the different file lines that the claim shows.</summary>
    public Coverage Coverage(CallLines text, int maxSamples)
    {
        var matched = new HashSet<string>(StringComparer.Ordinal);
        var samples = new List<string>();
        foreach (var (_, filePosition) in Pairs)
            if (matched.Add(File[filePosition]) && samples.Count < maxSamples)
                samples.Add(File[filePosition]);
        var textLines = Pairs.Select(pair => text.TextLine(pair.TextPosition)).Distinct().Order().ToList();
        return new Coverage(matched.Count, File.DistinctCount, samples, textLines);
    }

    /// <summary>
    /// Picks the blocks of one file that show the most free text lines. A file
    /// line can give only one text line, so a file that is shown once cannot
    /// also claim a copy of its lines that another file gives.
    /// </summary>
    /// <param name="taken">Text lines that other files gave.</param>
    /// <param name="fileUsed">File lines that this file already gave. The method marks the new ones.</param>
    public static LineClaim Make(FileLines file, IReadOnlyList<LineBlock> blocks, bool[] taken, int minRun, bool[] fileUsed)
    {
        var pairs = new List<(int, int)>();
        foreach (var block in blocks.OrderByDescending(block => Free(block, taken)).ThenBy(block => block.TextStart))
        {
            var (start, length) = LongestFreeRun(block, taken, fileUsed);
            if (length < minRun)
                continue;
            for (var offset = start; offset < start + length; offset++)
            {
                pairs.Add((block.TextStart + offset, block.FileStart + offset));
                fileUsed[block.FileStart + offset] = true;
            }
        }
        pairs.Sort();
        return new LineClaim(file, pairs);
    }

    private static int Free(LineBlock block, bool[] taken)
    {
        var free = 0;
        for (var offset = 0; offset < block.Length; offset++)
            if (!taken[block.TextStart + offset])
                free++;
        return free;
    }

    private static (int Start, int Length) LongestFreeRun(LineBlock block, bool[] taken, bool[] fileUsed)
    {
        (int Start, int Length) best = (0, 0);
        var runStart = 0;
        for (var offset = 0; offset <= block.Length; offset++)
        {
            var free = offset < block.Length && !taken[block.TextStart + offset] && !fileUsed[block.FileStart + offset];
            if (free)
                continue;
            if (offset - runStart > best.Length)
                best = (runStart, offset - runStart);
            runStart = offset + 1;
        }
        return best;
    }
}

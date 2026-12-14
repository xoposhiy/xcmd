// @implements collect-file-action-dataset
using System.Text;
using System.Text.RegularExpressions;

namespace Sminer.Labeling;

/// <summary>
/// The evidence lines of a call text, in order. Each text line also has readings
/// without the usual decorations that tools add: line number prefixes,
/// grep-style <c>file:line:</c> prefixes, and diff markers.
/// </summary>
public sealed partial class CallLines
{
    private readonly List<int> textLines = [];
    private readonly List<string[]> readings = [];
    private readonly HashSet<string> known = new(StringComparer.Ordinal);

    public CallLines(string text)
    {
        var index = 0;
        foreach (var raw in LineMatching.SplitLines(text))
        {
            var line = LineMatching.Normalize(raw);
            var lineReadings = Readings(line).Where(LineMatching.IsEvidence).Distinct().ToArray();
            if (lineReadings.Length > 0)
            {
                textLines.Add(index);
                readings.Add(lineReadings);
                known.UnionWith(lineReadings);
            }
            index++;
        }
    }

    /// <summary>The number of evidence lines.</summary>
    public int Count => textLines.Count;

    /// <summary>The index of the text line that gives evidence line <paramref name="position"/>.</summary>
    public int TextLine(int position) => textLines[position];

    public IReadOnlyList<string> ReadingsAt(int position) => readings[position];

    public bool Contains(string line) => known.Contains(line);

    private static IEnumerable<string> Readings(string line)
    {
        yield return line;

        // A number prefix can be followed by a mark ("12:") or only by a tab
        // ("12\t| table row"). Both readings are kept, because the mark can also be
        // the start of the line content.
        yield return NumberPrefix().Replace(line, "", 1).TrimStart();
        yield return NumberMarkPrefix().Replace(line, "", 1).TrimStart();
        yield return GrepLocationPrefix().Replace(line, "", 1).TrimStart();
        if (line.Length > 1 && line[0] is '+' or '-' or '>' or '<')
            yield return line[1..].TrimStart();
    }

    // "12\t". Normalized lines have the tab as a space.
    [GeneratedRegex(@"^\d+\s")]
    private static partial Regex NumberPrefix();

    // "12→", "12:", "12|", "12-"
    [GeneratedRegex(@"^\d+\s*(?:→|:|\||-)")]
    private static partial Regex NumberMarkPrefix();

    // "docs/a.md:12:", "C:\repo\a.md:12-"
    [GeneratedRegex(@"^.{0,400}?:\d+[:\-]")]
    private static partial Regex GrepLocationPrefix();
}

/// <summary>The evidence lines of a file, in order.</summary>
public sealed class FileLines
{
    private readonly string[] lines;
    private readonly Dictionary<string, List<int>> positions = new(StringComparer.Ordinal);

    public FileLines(string content)
    {
        lines = [.. LineMatching.SplitLines(content).Select(LineMatching.Normalize).Where(LineMatching.IsEvidence)];
        for (var position = 0; position < lines.Length; position++)
        {
            if (!positions.TryGetValue(lines[position], out var list))
                positions[lines[position]] = list = [];
            list.Add(position);
        }
    }

    public int Count => lines.Length;

    /// <summary>The number of different evidence lines. A repeated line counts once.</summary>
    public int DistinctCount => positions.Count;

    public string this[int position] => lines[position];

    public IReadOnlyList<int> Find(string line) => positions.TryGetValue(line, out var list) ? list : [];

    public bool SharesAnyLine(CallLines text) => positions.Keys.Any(text.Contains);

    public bool SameLines(FileLines other) => lines.AsSpan().SequenceEqual(other.lines);
}

/// <summary>
/// A run of consecutive evidence lines that a call text and a file have in the
/// same order. Lines that are not evidence, such as blank lines and lone
/// braces, do not break a run.
/// </summary>
public readonly record struct LineBlock(int TextStart, int FileStart, int Length);

public static class LineMatching
{
    /// <summary>Lines shorter than this are too common to show where text came from.</summary>
    public const int MinEvidenceLength = 8;

    public static string Normalize(string line)
    {
        var builder = new StringBuilder(line.Length);
        var pendingSpace = false;
        foreach (var ch in line)
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
                builder.Append(' ');
            pendingSpace = false;
            builder.Append(ch);
        }
        return builder.ToString();
    }

    public static bool IsEvidence(string line) =>
        line.Length >= MinEvidenceLength && line.Any(char.IsLetterOrDigit);

    internal static IEnumerable<string> SplitLines(string text) =>
        text.Split('\n').Select(line => line.TrimEnd('\r'));

    /// <summary>All longest runs of lines that <paramref name="file"/> and <paramref name="text"/> share.</summary>
    public static IReadOnlyList<LineBlock> Blocks(FileLines file, CallLines text)
    {
        var blocks = new List<LineBlock>();
        if (!file.SharesAnyLine(text))
            return blocks;

        // Run lengths by file position, for the runs that end at the previous text line.
        var previous = new Dictionary<int, int>();
        for (var position = 0; position < text.Count; position++)
        {
            var current = new Dictionary<int, int>();
            foreach (var reading in text.ReadingsAt(position))
                foreach (var filePosition in file.Find(reading))
                    current[filePosition] = previous.GetValueOrDefault(filePosition - 1) + 1;
            AddEnded(previous, current, position, blocks);
            previous = current;
        }
        AddEnded(previous, [], text.Count, blocks);
        return blocks;
    }

    private static void AddEnded(Dictionary<int, int> previous, Dictionary<int, int> current, int position, List<LineBlock> blocks)
    {
        foreach (var (filePosition, length) in previous)
            if (!current.ContainsKey(filePosition + 1))
                blocks.Add(new LineBlock(position - length, filePosition - length + 1, length));
    }
}

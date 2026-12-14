// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Model;

// A line that grep, rg or the Claude Grep tool prints for a match in a named file:
// `path:12:text`, `path:12:3:text`, `path-12-text` for a context line, or `path: text` without a line number.
// `uniq -c` puts a right-aligned count before the path.
internal static class SearchMatchLine
{
    private const string Count = @"(?:[ \t]+\d+[ \t])?";
    private static readonly Regex Numbered = new($@"^{Count}((?:[A-Za-z]:)?[^:\r\n]+?)(?::\d+(?::\d+)?[:-]|-\d+-)");
    private static readonly Regex Unnumbered = new($@"^{Count}((?:[A-Za-z]:)?[^:\r\n]+?):[ \t]*\S");

    // Returns the file path at the start of the line, or null when the line does not start with a file path.
    public static string? FindPath(string line) => Find(line)?.Path;

    // Returns the parts of the line, or null when the line does not start with a file path.
    public static SearchMatch? Find(string line)
    {
        var match = Numbered.Match(line);
        var numbered = match.Success;
        if (!numbered)
            match = Unnumbered.Match(line);
        var path = match.Groups[1];
        if (!match.Success || !RecordedPaths.LooksLikeFile(path.Value) || IsSentence(path.Value))
            return null;
        var text = numbered ? line[match.Length..] : line[(path.Index + path.Length + 1)..];
        return new(path.Value, text, numbered && match.Value.EndsWith('-'));
    }

    // Words with spaces and no folder, such as `ERROR Namespace Xcmd.Core: 3017 lines`, are a report line and not a file name.
    private static bool IsSentence(string path) => path.Trim().Any(char.IsWhiteSpace) && path.IndexOfAny(['/', '\\']) < 0;
}

// The text is the printed line of the file. A context line is printed near a match and does not match itself.
internal sealed record SearchMatch(string Path, string Text, bool IsContext);

// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Model;

// A line that grep, rg or the Claude Grep tool prints for a match in a named file:
// `path:12:text`, `path:12:3:text`, `path-12-text` for a context line, or `path: text` without a line number.
internal static class SearchMatchLine
{
    private static readonly Regex Numbered = new(@"^((?:[A-Za-z]:)?[^:\r\n]+?)(?::\d+(?::\d+)?[:-]|-\d+-)");
    private static readonly Regex Unnumbered = new(@"^((?:[A-Za-z]:)?[^:\r\n]+?):[ \t]*\S");

    // Returns the file path at the start of the line, or null when the line does not start with a file path.
    public static string? FindPath(string line)
    {
        var match = Numbered.Match(line);
        if (!match.Success) match = Unnumbered.Match(line);
        return match.Success && RecordedPaths.LooksLikeFile(match.Groups[1].Value) ? match.Groups[1].Value : null;
    }
}

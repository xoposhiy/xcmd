// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal static class SearchOutput
{
    private static readonly Regex SearchHit = new(@"^((?:[A-Za-z]:)?[^:\r\n]+?)(?::\d+(?::\d+)?[:-]|-\d+-)");
    private static readonly Regex SearchText = new(@"^((?:[A-Za-z]:)?[^:\r\n]+?):[ \t]*\S");

    internal static string? MatchPath(string line)
    {
        var hit = SearchHit.Match(line);
        if (!hit.Success) hit = SearchText.Match(line);
        return hit.Success && RecordedPaths.LooksLikeFile(hit.Groups[1].Value) ? hit.Groups[1].Value : null;
    }
}

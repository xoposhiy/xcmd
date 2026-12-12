// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Recognition.Shared;

namespace Xcmd.Core.SessionFileActions.Recognition.Claude;

internal static class ClaudeFileActions
{
    private static readonly Regex NumberedLine = new(@"^\d+[:-]");
    private static readonly Regex CountLine = new(@"^(?<path>.+):\d+$");
    private static readonly Regex ListedPath = new(@"^[\w./\\-]+$");

    internal static void Observe(FileActionEvidence evidence, string tool, NativeInput input)
    {
        var result = evidence.Call.Result;
        if (tool is "glob" or "grep")
        {
            ObserveSearch(evidence, input, result);
            return;
        }
        var action = tool switch
        {
            "read" => NativeReadResult.Classify(input, result),
            "write" when result?.Status != ToolStatus.Failed => FileAction.WriteFull,
            "edit" or "multiedit" or "notebookedit" when result?.Status != ToolStatus.Failed => FileAction.WritePart,
            _ => null
        };
        evidence.Record(input.Path, action);
    }

    private static void ObserveSearch(FileActionEvidence evidence, NativeInput input, ToolResult? result)
    {
        if (result?.Status == ToolStatus.Failed || result?.Output is not { } output) return;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (input.Mode == "content")
            {
                var path = NumberedLine.IsMatch(line) ? input.Path : SearchOutput.MatchPath(line);
                evidence.Record(path, FileAction.ReadPart);
            }
            else if (input.Mode == "count" && CountLine.Match(line) is { Success: true } count)
            {
                evidence.Record(count.Groups["path"].Value);
            }
            else if (ListedPath.IsMatch(line) || RecordedPaths.LooksLikeFile(line) && !line.StartsWith("Found "))
            {
                evidence.Record(line);
            }
        }
    }
}

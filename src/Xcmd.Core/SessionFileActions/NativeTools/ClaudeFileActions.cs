// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;

namespace Xcmd.Core.SessionFileActions.NativeTools;

// Claude Code Read, Write, Edit, MultiEdit, NotebookEdit, Glob and Grep calls.
internal static class ClaudeFileActions
{
    private static readonly Regex NumberedLine = new(@"^\d+[:-]");
    private static readonly Regex CountLine = new(@"^(?<path>.+):\d+$");
    private static readonly Regex ListedPath = new(@"^[\w./\\-]+$");
    private static readonly string[] Tools = ["read", "write", "edit", "multiedit", "notebookedit", "glob", "grep"];

    public static bool Handles(string tool) => Tools.Contains(tool);

    public static List<RecognizedFile> Recognize(ToolCall call, RecordedPaths paths)
    {
        var tool = call.ShortToolName;
        if (call.Input is not NativeInput input || !Handles(tool))
            return [];
        var result = call.Result;
        if (tool is "glob" or "grep")
            return RecognizeSearch(input, result, paths);
        var action = tool switch
        {
            "read" => NativeReadResult.Classify(input, result),
            "write" when result?.Status != ToolStatus.Failed => FileAction.WriteFull,
            "edit" or "multiedit" or "notebookedit" when result?.Status != ToolStatus.Failed => FileAction.WritePart,
            _ => (FileAction?)null
        };
        return paths.ToRecognizedFile(input.Path, action) is { } file ? [file] : [];
    }

    private static List<RecognizedFile> RecognizeSearch(NativeInput input, ToolResult? result, RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        if (result?.Status == ToolStatus.Failed || result?.Output is not { } output)
            return files;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (input.Mode == "content")
            {
                var path = NumberedLine.IsMatch(line) ? input.Path : SearchMatchLine.FindPath(line);
                Record(path, FileAction.ReadPart);
            }
            else if (input.Mode == "count" && CountLine.Match(line) is { Success: true } count)
            {
                Record(count.Groups["path"].Value, null);
            }
            else if (ListedPath.IsMatch(line) || RecordedPaths.LooksLikeFile(line) && !line.StartsWith("Found "))
            {
                Record(line, null);
            }
        }
        return files;

        void Record(string? path, FileAction? action)
        {
            if (paths.ToRecognizedFile(path, action) is { } file)
                files.Add(file);
        }
    }
}

// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal static class NativeFileActions
{
    private static readonly Regex NumberedLine = new(@"^\d+[:-]");
    private static readonly Regex CountLine = new(@"^(?<path>.+):\d+$");
    private static readonly Regex ListedPath = new(@"^[\w./\\-]+$");

    internal static void Observe(Recognition evidence)
    {
        var call = evidence.Call;
        if (call.Input is FileChangesInput changes)
        {
            foreach (var change in changes.Changes.Concat(call.Result?.ConfirmedChanges ?? []).Distinct())
            {
                var confirmed = call.Result?.ConfirmedChanges?.Any(item => item.Path == change.Path && item.Kind == change.Kind) == true;
                var action = change.Kind switch
                {
                    FileChangeKind.Add => FileAction.WriteFull,
                    FileChangeKind.Update => FileAction.WritePart,
                    _ => (FileAction?)null
                };
                evidence.Record(change.Path, call.Result?.Status == ToolStatus.Failed && !confirmed ? null : action);
                evidence.Record(change.Destination);
            }
        }
        else if (call.Input is NativeInput input) ObserveNative(evidence, input);
    }

    private static void ObserveNative(Recognition evidence, NativeInput input)
    {
        var call = evidence.Call;
        var tool = FileActionRecognizer.ToolName(call);
        var result = call.Result;
        if (tool is "glob" or "grep")
        {
            ObserveSearch(evidence, input, result);
            return;
        }
        var action = tool switch
        {
            "read" or "view_image" or "imageview" => ReadAction(input, result),
            "write" when result?.Status != ToolStatus.Failed => FileAction.WriteFull,
            "edit" or "multiedit" or "notebookedit" when result?.Status != ToolStatus.Failed => FileAction.WritePart,
            _ => null
        };
        evidence.Record(input.Path, action);
    }

    private static void ObserveSearch(Recognition evidence, NativeInput input, ToolResult? result)
    {
        if (result?.Status == ToolStatus.Failed || result?.Output is not { } output) return;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (input.Mode == "content")
            {
                var path = NumberedLine.IsMatch(line) ? input.Path : ShellOutput.SearchPath(line);
                evidence.Record(path, FileAction.ReadPart);
            }
            else if (input.Mode == "count" && CountLine.Match(line) is { Success: true } count)
            {
                evidence.Record(count.Groups["path"].Value);
            }
            else if (ListedPath.IsMatch(line) || ShellSyntax.FileLike(line) && !line.StartsWith("Found "))
            {
                evidence.Record(line);
            }
        }
    }

    private static FileAction? ReadAction(NativeInput input, ToolResult? result)
    {
        if (result?.Status == ToolStatus.Failed || Regex.IsMatch(result?.Output ?? "",
            @"\A(?:File does not exist|No such file|<tool_use_error)", RegexOptions.IgnoreCase)) return null;
        if (input.Offset is null or 0 or 1 && input.Limit == null && result is { Status: ToolStatus.Succeeded, Truncated: false } &&
            (result.HasMedia || result.Output != null))
            return FileAction.ReadFull;
        return FileAction.ReadPart;
    }
}

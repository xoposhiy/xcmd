// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal static class NativeReadResult
{
    internal static FileAction? Classify(NativeInput input, ToolResult? result)
    {
        if (result?.Status == ToolStatus.Failed || Regex.IsMatch(result?.Output ?? "",
            @"\A(?:File does not exist|No such file|<tool_use_error)", RegexOptions.IgnoreCase)) return null;
        if (input.Offset is null or 0 or 1 && input.Limit == null && result is { Status: ToolStatus.Succeeded, Truncated: false } &&
            (result.HasMedia || result.Output != null))
            return FileAction.ReadFull;
        return FileAction.ReadPart;
    }
}

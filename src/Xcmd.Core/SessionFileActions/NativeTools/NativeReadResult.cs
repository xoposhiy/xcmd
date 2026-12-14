// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;

namespace Xcmd.Core.SessionFileActions.NativeTools;

// The result of a native read or image view tool.
internal static class NativeReadResult
{
    // Returns ReadFull when the tool delivered the whole file, ReadPart for a fragment, or null when the read failed.
    public static FileAction? Classify(NativeInput input, ToolResult? result)
    {
        if (result?.Status == ToolStatus.Failed || Regex.IsMatch(result?.Output ?? "",
            @"\A(?:File does not exist|No such file|<tool_use_error)", RegexOptions.IgnoreCase))
            return null;
        if (input.Offset is null or 0 or 1 && input.Limit == null && result is { Status: ToolStatus.Succeeded, Truncated: false } &&
            (result.HasMedia || result.Output != null))
            return FileAction.ReadFull;
        return FileAction.ReadPart;
    }
}

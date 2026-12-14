// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;

namespace Xcmd.Core.SessionFileActions.NativeTools;

// A tool without its own file rule, such as an MCP tool, names the path from its `file_path`, `notebook_path` or `path` argument.
// The path is a mention because the tool contract does not say whether the tool read or wrote the file.
internal static class OtherToolPaths
{
    public static List<RecognizedFile> Recognize(ToolCall call, RecordedPaths paths)
    {
        var tool = call.ShortToolName;
        if (call.Input is not NativeInput input || ClaudeFileActions.Handles(tool) || CodexFileActions.IsImageView(tool))
            return [];
        return paths.ToRecognizedFile(input.Path, null) is { } file ? [file] : [];
    }
}

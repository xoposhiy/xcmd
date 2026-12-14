// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;

namespace Xcmd.Core.SessionFileActions.NativeTools;

// Codex apply_patch and image view calls.
internal static class CodexFileActions
{
    // A poll sends input to a running shell call. The original call owns the file actions.
    public static bool IsPoll(ToolCall call) => call.ShortToolName == "write_stdin";

    public static bool IsImageView(string tool) => tool is "view_image" or "imageview";

    public static List<RecognizedFile> RecognizeImageView(ToolCall call, RecordedPaths paths) =>
        call.Input is NativeInput input && IsImageView(call.ShortToolName) &&
        paths.ToRecognizedFile(input.Path, NativeReadResult.Classify(input, call.Result)) is { } file ? [file] : [];

    public static List<RecognizedFile> RecognizeChanges(ToolCall call, RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        if (call.Input is not FileChangesInput changes)
            return files;
        var result = call.Result;
        var confirmedChanges = result?.ConfirmedChanges ?? [];
        foreach (var change in changes.Changes.Concat(confirmedChanges).Distinct())
        {
            var confirmed = confirmedChanges.Any(item => item.Path == change.Path && item.Kind == change.Kind);
            var action = change.Kind switch
            {
                FileChangeKind.Add => FileAction.WriteFull,
                FileChangeKind.Update => FileAction.WritePart,
                _ => (FileAction?)null
            };
            Record(change.Path, result?.Status == ToolStatus.Failed && !confirmed ? null : action);
            Record(change.Destination, null);
        }
        return files;

        void Record(string? path, FileAction? action)
        {
            if (paths.ToRecognizedFile(path, action) is { } file)
                files.Add(file);
        }
    }
}

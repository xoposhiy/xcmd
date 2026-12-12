// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions.Recognition.Shared;

namespace Xcmd.Core.SessionFileActions.Recognition.Codex;

internal static class CodexFileActions
{
    internal static bool IsPoll(string tool) => tool == "write_stdin";

    internal static bool IsImageView(string tool) => tool is "view_image" or "imageview";

    internal static void ObserveImageView(FileActionEvidence evidence, NativeInput input) =>
        evidence.Record(input.Path, NativeReadResult.Classify(input, evidence.Call.Result));

    internal static void ObserveChanges(FileActionEvidence evidence, FileChangesInput changes)
    {
        var result = evidence.Call.Result;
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
            evidence.Record(change.Path, result?.Status == ToolStatus.Failed && !confirmed ? null : action);
            evidence.Record(change.Destination);
        }
    }
}

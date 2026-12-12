// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions.Recognition.Claude;
using Xcmd.Core.SessionFileActions.Recognition.Codex;
using Xcmd.Core.SessionFileActions.Recognition.Shared;

namespace Xcmd.Core.SessionFileActions;

public static class FileActionRecognizer
{
    public static IReadOnlyList<RecognizedFile> Recognize(ToolCall call)
    {
        var tool = call.Tool.Split('.')[^1].ToLowerInvariant();
        if (CodexFileActions.IsPoll(tool)) return [];

        var evidence = new FileActionEvidence(call);
        switch (call.Input)
        {
            case FileChangesInput changes:
                CodexFileActions.ObserveChanges(evidence, changes);
                break;
            case NativeInput native when CodexFileActions.IsImageView(tool):
                CodexFileActions.ObserveImageView(evidence, native);
                break;
            case NativeInput native:
                ClaudeFileActions.Observe(evidence, tool, native);
                break;
            case ShellInput:
                evidence.Shell?.Observe(evidence);
                break;
        }

        PathMentions.Observe(evidence);
        return evidence.Files();
    }
}

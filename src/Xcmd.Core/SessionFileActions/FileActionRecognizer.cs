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

        var evidence = new FileActionEvidence(call.WorkingDirectory, PathMentions.Home(call));
        var result = call.Result;
        switch (call.Input)
        {
            case FileChangesInput changes:
                CodexFileActions.ObserveChanges(evidence, changes, result);
                break;
            case NativeInput native when CodexFileActions.IsImageView(tool):
                CodexFileActions.ObserveImageView(evidence, native, result);
                break;
            case NativeInput native:
                ClaudeFileActions.Observe(evidence, tool, native, result);
                break;
            case ShellInput shell:
                new ShellFileActions(shell, result, evidence).Observe();
                break;
        }

        PathMentions.Observe(evidence, result?.Output);
        return evidence.Files();
    }
}

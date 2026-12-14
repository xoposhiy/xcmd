// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.NativeTools;
using Xcmd.Core.SessionFileActions.Shell;

namespace Xcmd.Core.SessionFileActions;

public static class FileActionRecognizer
{
    // Each recognizer returns no files for a call that it does not handle.
    private static readonly Func<ToolCall, RecordedPaths, List<RecognizedFile>>[] Recognizers =
    [
        CodexFileActions.RecognizeChanges,
        CodexFileActions.RecognizeImageView,
        ClaudeFileActions.Recognize,
        OtherToolPaths.Recognize,
        ShellFileActions.Recognize
    ];

    public static IReadOnlyList<RecognizedFile> Recognize(ToolCall call)
    {
        if (CodexFileActions.IsPoll(call))
            return [];
        var paths = new RecordedPaths(call.WorkingDirectory ?? "", PathMentions.FindHomeDirectory(call));
        var files = Recognizers.SelectMany(recognize => recognize(call, paths)).ToList();
        files.AddRange(PathMentions.Recognize(call.Result?.Output, files, paths));
        return Merge(files);
    }

    // A path with an action replaces mentions of the same path. The first spelling of a path wins.
    private static RecognizedFile[] Merge(IReadOnlyList<RecognizedFile> files)
    {
        var spellings = new Dictionary<string, string>(StringComparer.Ordinal);
        var withAction = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var key = RecordedPaths.ComparisonKey(file.Path);
            spellings.TryAdd(key, file.Path);
            if (file.Action.HasValue)
                withAction.Add(key);
        }
        return files.Select(file => (File: file, Key: RecordedPaths.ComparisonKey(file.Path)))
            .Where(item => item.File.Action.HasValue || !withAction.Contains(item.Key))
            .Select(item => item.File with { Path = spellings[item.Key] }).Distinct().ToArray();
    }
}

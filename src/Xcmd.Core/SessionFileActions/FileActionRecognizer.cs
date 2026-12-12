// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions;

public static class FileActionRecognizer
{
    private static readonly Action<Recognition>[] Recognizers =
    [
        NativeFileActions.Observe,
        ShellFileActions.ObserveCommands,
        ShellFileActions.ObserveScripts,
        ShellFileActions.ObserveOutput,
        PathMentions.Observe
    ];

    public static IReadOnlyList<RecognizedFile> Recognize(ToolCall call)
    {
        if (ToolName(call) == "write_stdin") return [];
        var context = new Recognition(call);
        foreach (var recognize in Recognizers) recognize(context);
        return context.Files();
    }

    internal static string ToolName(ToolCall call) => call.Tool.Split('.')[^1].ToLowerInvariant();
}

internal sealed class Recognition
{
    private readonly List<RecognizedFile> predictions = [];
    internal Recognition(ToolCall call)
    {
        Call = call;
        Paths = new(call.WorkingDirectory ?? "", PathMentions.Home(call));
        Directory = Paths.Absolute(call.WorkingDirectory ?? "", "");
        Shell = call.Input is ShellInput input ? new(input, call.Result, Paths, Directory ?? "") : null;
    }

    internal ToolCall Call { get; }
    internal RecordedPaths Paths { get; }
    internal string? Directory { get; }
    internal ShellFileActions? Shell { get; }
    internal IEnumerable<string> ContentFiles => predictions
        .Where(file => file.Action is FileAction.ReadFull or FileAction.ReadPart).Select(file => file.Path);

    internal void Record(string? value, FileAction? action = null, string? cwd = null)
    {
        if (value != null && Paths.Absolute(value, cwd ?? Directory ?? "") is { } path)
            predictions.Add(new(path, action));
    }

    internal IReadOnlyList<RecognizedFile> Files()
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        var actions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in predictions)
        {
            var key = RecordedPaths.Key(file.Path);
            paths.TryAdd(key, file.Path);
            if (file.Action.HasValue) actions.Add(key);
        }
        return predictions.Select(file => (File: file, Key: RecordedPaths.Key(file.Path)))
            .Where(item => item.File.Action.HasValue || !actions.Contains(item.Key))
            .Select(item => item.File with { Path = paths[item.Key] }).Distinct().ToArray();
    }
}

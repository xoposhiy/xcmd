// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Model;

// Paths that a tool result names in its text. A mention proves no read or write.
internal static class PathMentions
{
    private static readonly Regex Link = new(@"\[[^\]\r\n]*\]\(\s*(?:<(?<target>[^>\r\n]+)>|(?<target>[^\s()]+))");
    // A mention starts after a space, a quote or an opening bracket. Text such as `.../Shared/File.cs` or `$(Tools)/Roslyn/a.dll`
    // continues a shortened path or an expression.
    private static readonly Regex Explicit = new("""(?<=^|[\s"'(\[<=,\x60])(?:file:///|[A-Za-z]:[/\\]|\.{1,2}[/\\]|~/|/)(?:[^ \t\r\n"'<>|:()\x60]+)""");
    private static readonly Regex Quoted = new("""["']((?:[A-Za-z]:[/\\]|\.{1,2}[/\\]|~/|/)[^"'\r\n]+)["']""");

    // Returns the home directory that a shell call prints, or null when the call does not show one path for `~`.
    // The call shows the home directory when it prints `~` or $HOME, or when it names `~/x` and prints one absolute path that ends with `/x`.
    public static string? FindHomeDirectory(ToolCall call)
    {
        if (call.Input is not ShellInput input || call.Result?.Output is not { } output)
            return null;
        if (input.Command.Trim() is "echo ~" or "echo \"$HOME\"" or "Write-Output $HOME" or "Write-Output $env:USERPROFILE")
            return output.Trim();

        var homes = new HashSet<string>(StringComparer.Ordinal);
        var absolutePaths = FindAbsoluteMentions(output).ToArray();
        foreach (var mention in FindMentions(input.Command).Where(path => path.StartsWith("~/")))
        {
            foreach (var absolute in absolutePaths)
                if (absolute.EndsWith(mention[1..], StringComparison.Ordinal))
                    homes.Add(absolute[..^(mention.Length - 1)]);
        }
        return homes.Count == 1 ? homes.Single() : null;
    }

    // Relative link targets resolve from the folder of the file that the call read, or from the working directory when it read none.
    public static List<RecognizedFile> Recognize(string? output, IReadOnlyList<RecognizedFile> recognized, RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        if (string.IsNullOrEmpty(output))
            return files;
        var directory = ReadDirectory(recognized, paths);
        var plainOutput = Link.Replace(output, " ");
        AddAbsoluteMentions(files, plainOutput, paths);
        AddWorkingDirectoryMentions(files, plainOutput, paths);
        AddLinkTargets(files, output, directory, paths);
        return files;
    }

    private static string? ReadDirectory(IReadOnlyList<RecognizedFile> recognized, RecordedPaths paths)
    {
        var folders = recognized.Where(file => file.Action is FileAction.ReadFull or FileAction.ReadPart)
            .Select(file => ParentDirectory(file.Path)).DistinctBy(RecordedPaths.ComparisonKey).Take(2).ToArray();
        return folders.Length switch
        {
            0 => paths.WorkingDirectory,
            1 => folders[0],
            _ => null
        };
    }

    private static void AddAbsoluteMentions(List<RecognizedFile> files, string output, RecordedPaths paths)
    {
        foreach (var path in FindAbsoluteMentions(output))
            AddRecognizedFile(files, paths, path, null);
    }

    // A plain `./x` mention is usually printed by a command such as find or a script, which names paths from the working directory.
    private static void AddWorkingDirectoryMentions(List<RecognizedFile> files, string output, RecordedPaths paths)
    {
        foreach (var mention in FindMentions(output))
            if (mention.StartsWith('.') || mention.StartsWith("~/"))
                AddRecognizedFile(files, paths, mention, paths.WorkingDirectory);
    }

    private static void AddLinkTargets(List<RecognizedFile> files, string output, string? directory, RecordedPaths paths)
    {
        foreach (Match link in Link.Matches(output))
        {
            var target = link.Groups["target"].Value.Split('#', '?')[0];
            if (target.Length > 0)
                AddRecognizedFile(files, paths, Uri.UnescapeDataString(target), directory);
        }
    }

    private static void AddRecognizedFile(List<RecognizedFile> files, RecordedPaths paths, string target, string? directory)
    {
        if ((directory != null || RecordedPaths.IsAbsolute(target.Replace('\\', '/'))) &&
            paths.ToRecognizedFile(target, null, directory) is { } file)
            files.Add(file);
    }

    private static IEnumerable<string> FindMentions(string text) => Quoted.Matches(text).Select(match => match.Groups[1].Value)
        .Concat(Explicit.Matches(Quoted.Replace(text, "")).Select(match => match.Value.TrimEnd('.', ',', ';', ']', '}')));

    private static IEnumerable<string> FindAbsoluteMentions(string text) => FindMentions(text).Select(path => path.Replace('\\', '/'))
        .Where(path => RecordedPaths.IsAbsolute(path) || path.StartsWith("file:///"))
        .Where(RecordedPaths.LooksLikeFileOrUri);

    private static string ParentDirectory(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash is 0 or 2 ? path[..(slash + 1)] : path[..slash];
    }
}

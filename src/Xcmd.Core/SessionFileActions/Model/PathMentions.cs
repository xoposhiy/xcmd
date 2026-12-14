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
        var readFolders = recognized.Where(file => file.Action is FileAction.ReadFull or FileAction.ReadPart)
            .Select(file => ParentDirectory(file.Path)).DistinctBy(RecordedPaths.ComparisonKey).Take(2).ToArray();
        var directory = readFolders.Length switch
        {
            0 => paths.WorkingDirectory,
            1 => readFolders[0],
            _ => null
        };
        var plainOutput = Link.Replace(output, " ");
        foreach (var path in FindAbsoluteMentions(plainOutput))
            Record(path, null);
        // A plain `./x` mention is usually printed by a command such as find or a script, which names paths from the working directory.
        foreach (var mention in FindMentions(plainOutput))
            if (mention.StartsWith('.') || mention.StartsWith("~/"))
                RecordFrom(mention, paths.WorkingDirectory);
        foreach (Match link in Link.Matches(output))
        {
            var target = link.Groups["target"].Value.Split('#', '?')[0];
            if (target.Length > 0)
                RecordFrom(Uri.UnescapeDataString(target), directory);
        }
        return files;

        void RecordFrom(string target, string? baseDirectory)
        {
            if (baseDirectory != null || RecordedPaths.IsAbsolute(target.Replace('\\', '/')))
                Record(target, baseDirectory);
        }

        void Record(string target, string? baseDirectory)
        {
            if (paths.ToRecognizedFile(target, null, baseDirectory) is { } file)
                files.Add(file);
        }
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

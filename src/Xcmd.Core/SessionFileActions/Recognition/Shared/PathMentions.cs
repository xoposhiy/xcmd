// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal static class PathMentions
{
    private static readonly Regex Link = new(@"\[[^\]\r\n]*\]\(\s*(?:<(?<target>[^>\r\n]+)>|(?<target>[^\s()]+))");
    private static readonly Regex Explicit = new("""(?<![\w$:/\\])(?:file:///|[A-Za-z]:[/\\]|\.{1,2}[/\\]|~/|/)(?:[^ \t\r\n"'<>|:()\x60]+)""");
    private static readonly Regex Quoted = new("""["']((?:[A-Za-z]:[/\\]|\.{1,2}[/\\]|~/|/)[^"'\r\n]+)["']""");

    internal static string? Home(ToolCall call)
    {
        if (call.Input is not ShellInput input || call.Result?.Output is not { } output) return null;
        if (input.Command.Trim() is "echo ~" or "echo \"$HOME\"" or "Write-Output $HOME" or "Write-Output $env:USERPROFILE")
            return output.Trim();

        var homes = new HashSet<string>(StringComparer.Ordinal);
        var absolutePaths = AbsoluteMentions(output).ToArray();
        foreach (var mention in Mentions(input.Command).Where(path => path.StartsWith("~/")))
        {
            foreach (var absolute in absolutePaths)
                if (absolute.EndsWith(mention[1..], StringComparison.Ordinal))
                    homes.Add(absolute[..^(mention.Length - 1)]);
        }
        return homes.Count == 1 ? homes.Single() : null;
    }

    internal static void Observe(FileActionEvidence evidence)
    {
        var output = evidence.Call.Result?.Output;
        if (string.IsNullOrEmpty(output)) return;
        var directories = evidence.ContentFiles.Select(Parent).DistinctBy(RecordedPaths.Key).Take(2).ToArray();
        var directory = directories.Length switch
        {
            0 => evidence.Directory,
            1 => directories[0],
            _ => null
        };
        var plainOutput = Link.Replace(output, " ");
        foreach (var path in AbsoluteMentions(plainOutput)) evidence.Record(path);
        foreach (var mention in Mentions(plainOutput))
            if (mention.StartsWith('.') || mention.StartsWith("~/"))
                Add(mention, directory);
        foreach (Match link in Link.Matches(output))
        {
            var target = link.Groups["target"].Value.Split('#', '?')[0];
            if (target.Length > 0) Add(Uri.UnescapeDataString(target), directory);
        }

        void Add(string target, string? baseDirectory)
        {
            if (baseDirectory != null || RecordedPaths.IsAbsolute(target.Replace('\\', '/')))
                evidence.Record(target, cwd: baseDirectory);
        }
    }

    private static IEnumerable<string> Mentions(string text) => Quoted.Matches(text).Select(match => match.Groups[1].Value)
        .Concat(Explicit.Matches(Quoted.Replace(text, "")).Select(match => match.Value.TrimEnd('.', ',', ';', ']', '}')));

    private static IEnumerable<string> AbsoluteMentions(string text) => Mentions(text).Select(path => path.Replace('\\', '/'))
        .Where(path => RecordedPaths.IsAbsolute(path) || path.StartsWith("file:///"))
        .Where(RecordedPaths.LooksLikeFileOrUri);

    private static string Parent(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash is 0 or 2 ? path[..(slash + 1)] : path[..slash];
    }
}
